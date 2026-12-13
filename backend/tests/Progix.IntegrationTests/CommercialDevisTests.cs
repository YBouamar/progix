using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Devis vus par l'activité commerciale (lot 4) : avis poussés aux affaires à chaque changement d'état, panne de l'activité commerciale
/// sans effet sur le devis, devis d'un projet lus par <see cref="IPiecesAffaire"/> et commandé par <see cref="IDevisLookup.ValidesParProjetsAsync"/>.
/// </summary>
public class CommercialDevisTests(BaseDeTest bd) : TestIntegration(bd)
{
    /// <summary>Suivi des affaires de test : enregistre chaque avis, ou tombe en panne à la demande.</summary>
    private sealed class SuiviDeTest : ISuiviAffaires
    {
        private readonly List<EvenementPiece> _recus = [];
        public volatile bool Panne;
        public int Echecs;
        public List<EvenementPiece> Recus { get { lock (_recus) return [.. _recus]; } }

        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default)
        {
            if (Panne)
            {
                Interlocked.Increment(ref Echecs);
                throw new InvalidOperationException("Activité commerciale indisponible (panne simulée).");
            }
            lock (_recus) _recus.Add(evenement);
            return Task.CompletedTask;
        }
    }

    private static readonly SuiviDeTest Suivi = new();
    private static readonly SemaphoreSlim Verrou = new(1, 1);
    private static WebApplicationFactory<Program>? _derivee;

    /// <summary>
    /// Session du directeur sur une deuxième instance de l'API, sur la même base, dont le suivi des affaires est celui du test.
    /// Elle reste ouverte jusqu'à la fin de l'exécution : Hangfire garde en variables statiques le stockage et le journal de la dernière
    /// instance démarrée, que les autres tests utilisent ensuite (la base est supprimée à la fin, connexions comprises).
    /// </summary>
    private async Task<Session> DirecteurAvecSuiviDeTestAsync()
    {
        await Verrou.WaitAsync();
        try
        {
            _derivee ??= Bd.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            {
                s.RemoveAll<ISuiviAffaires>();
                s.AddSingleton<ISuiviAffaires>(Suivi);
            }));
        }
        finally { Verrou.Release(); }
        var dir = new Session(_derivee.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false }), "directeur");
        await dir.ConnecterAsync(BaseDeTest.MotDePasse);
        return dir;
    }

    [FactIntegration]
    public async Task Une_panne_du_suivi_des_affaires_ne_bloque_ni_l_envoi_ni_la_validation_ni_le_rejet_ni_la_nouvelle_version()
    {
        var dir = await DirecteurAvecSuiviDeTestAsync();
        var prep = new Preparation(Bd, dir);
        var projet = (await prep.ProjetAsync(await prep.ClientAsync(), Entites.Bbr)).Id();
        await prep.DalleAsync(projet);

        Suivi.Panne = true;
        var avant = Suivi.Echecs;
        try
        {
            var valide = await prep.DevisValideAsync(projet);
            Assert.Equal("valide", valide.Texte("etat"));
            var v2 = await dir.PostOk($"/api/devis/{valide.Id()}/nouvelle-version");
            Assert.Equal(2, v2["version"]!.GetValue<int>());
            var rejete = await dir.PostOk($"/api/devis/{v2.Id()}/annuler", new { motif = "Panne simulée du suivi des affaires" });
            Assert.Equal("annule", rejete.Texte("etat"));

            // Envoi, validation, remplacement et rejet ont bien tenté l'avis, chaque fois en échec.
            Assert.True(Suivi.Echecs - avant >= 4, $"{Suivi.Echecs - avant} échec(s) du suivi des affaires");
            Assert.Equal("annule", (await dir.GetOk($"/api/devis/{v2.Id()}")).Texte("etat"));
            Assert.Equal("remplace", (await dir.GetOk($"/api/devis/{valide.Id()}")).Texte("etat"));
        }
        finally { Suivi.Panne = false; }
    }

    [FactIntegration]
    public async Task Chaque_changement_d_etat_du_devis_est_signale_aux_affaires_et_le_rejet_d_office_est_marque()
    {
        var dir = await DirecteurAvecSuiviDeTestAsync();
        var prep = new Preparation(Bd, dir);
        var projet = (await prep.ProjetAsync(await prep.ClientAsync(), Entites.Bbr)).Id();
        await prep.DalleAsync(projet);

        // Devis A envoyé ; variante B envoyée puis validée : A est rejeté d'office.
        var a = (await dir.PostOk("/api/devis", new { projetId = projet })).Id();
        await dir.PostOk($"/api/devis/{a}/relecture", new { valide = true });
        await dir.PostOk($"/api/devis/{a}/envoyer");
        var b = (await dir.PostOk($"/api/devis/{a}/dupliquer")).Id();
        await dir.PostOk($"/api/devis/{b}/relecture", new { valide = true });
        await dir.PostOk($"/api/devis/{b}/envoyer");
        await dir.PostOk($"/api/devis/{b}/valider");
        // Nouvelle version de B (B remplacé), validée puis rejetée par la direction.
        var b2 = (await dir.PostOk($"/api/devis/{b}/nouvelle-version")).Id();
        await dir.PostOk($"/api/devis/{b2}/relecture", new { valide = true });
        await dir.PostOk($"/api/devis/{b2}/envoyer");
        await dir.PostOk($"/api/devis/{b2}/valider");
        await dir.PostOk($"/api/devis/{b2}/annuler", new { motif = "Le client renonce" });

        var recus = Suivi.Recus.Where(e => e.CibleId == projet).Select(e => (e.PieceId, e.Evenement, e.RejetDOffice)).ToList();
        Assert.Equal(
        [
            (a, EvenementsPiece.Envoye, false),
            (b, EvenementsPiece.Envoye, false),
            (a, EvenementsPiece.Rejete, true),
            (b, EvenementsPiece.Valide, false),
            (b, EvenementsPiece.Remplace, false),
            (b2, EvenementsPiece.Envoye, false),
            (b2, EvenementsPiece.Valide, false),
            (b2, EvenementsPiece.Rejete, false),
        ], recus);
        Assert.All(Suivi.Recus.Where(e => e.CibleId == projet), e => Assert.Equal((SourcesPieces.Projets, TypesPiece.Devis), (e.Source, e.Type)));
    }

    [FactIntegration]
    public async Task Les_devis_d_un_projet_se_lisent_avec_numero_etat_et_montant_et_le_commande_reprend_le_devis_valide()
    {
        var client = await Prep.ClientAsync();
        var projet = (await Prep.ProjetAsync(client, Entites.Apt)).Id();
        var d1 = await Prep.DalleAsync(projet, 300);
        var d2 = await Prep.DalleAsync(projet, 200);
        var valide = await Prep.DevisValideAsync(projet);
        // Une variante en brouillon après la validation : toutes les versions sont lues, état compris.
        var brouillon = (await Dir.PostOk("/api/devis", new { projetId = projet })).Id();
        var sansDevis = (await Prep.ProjetAsync(client, Entites.Apt)).Id();

        using var scope = Bd.Api.Services.CreateScope();
        var lecteur = scope.ServiceProvider.GetServices<IPiecesAffaire>().Single(p => p.Source == SourcesPieces.Projets);
        var pieces = await lecteur.PiecesAsync([projet, sansDevis]);

        Assert.Equal(2, pieces.Count);
        var v = pieces.Single(p => p.Id == valide.Id());
        Assert.Equal((TypesPiece.Devis, projet, valide.Texte("numero"), 1, "valide", Entites.Apt, client), (v.Type, v.CibleId, v.Numero, v.Version, v.Etat, v.Entite, v.ClientId));
        Assert.Equal(valide.Nombre("netHT"), v.MontantHT);
        Assert.Equal(valide.Nombre("totalTTC"), v.MontantTTC);
        Assert.NotNull(v.EnvoyeLe);
        Assert.NotNull(v.ValideLe);
        var b = pieces.Single(p => p.Id == brouillon);
        Assert.Equal("brouillon", b.Etat);
        Assert.Null(b.EnvoyeLe);

        var commandes = await scope.ServiceProvider.GetRequiredService<IDevisLookup>().ValidesParProjetsAsync([projet, sansDevis]);
        var c = Assert.Single(commandes).Value;
        Assert.Equal(projet, c.ProjetId);
        Assert.Equal(valide.Nombre("netHT"), c.NetHT);
        Assert.Equal(valide.Nombre("totalTTC"), c.TotalTTC);
        Assert.NotNull(c.PremiereValidation);
        Assert.Equal(new[] { d1, d2 }.Order(), c.DallesCommandees.Order());

        // Devis rejeté : il ne compte plus au commandé.
        await Dir.PostOk($"/api/devis/{valide.Id()}/annuler", new { motif = "Recul de l'affaire" });
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IDevisLookup>().ValidesParProjetsAsync([projet]));
    }

    [FactIntegration]
    public async Task Les_devis_d_un_projet_de_la_societe_du_groupe_sont_exclus_des_pieces_d_affaire()
    {
        var fiche = (await Dir.GetOk("/api/partenaires?q=AFRICA&pageSize=20"))["items"]!.AsArray()
            .First(p => p!["entiteGroupe"]?.GetValue<string>() == CessionGroupe.Acheteur)!.Id();
        var cession = (await Prep.ProjetAsync(fiche, Entites.Bbr)).Id();
        await Prep.DalleAsync(cession);
        await Prep.DevisValideAsync(cession);
        var normal = (await Prep.ProjetAsync(await Prep.ClientAsync(), Entites.Bbr)).Id();
        await Prep.DalleAsync(normal);
        await Prep.DevisValideAsync(normal);

        using var scope = Bd.Api.Services.CreateScope();
        var lecteur = scope.ServiceProvider.GetServices<IPiecesAffaire>().Single(p => p.Source == SourcesPieces.Projets);
        var pieces = await lecteur.PiecesAsync([cession, normal]);
        Assert.NotEmpty(pieces);
        Assert.All(pieces, p => Assert.Equal(normal, p.CibleId));
    }
}
