using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Passe sur les fichiers gelés entre les paliers 3 et 4 : recherche de partenaires en lecture seule, noms des intervenants des circuits,
/// avis « livre » d'un bon de livraison de projet, fiche d'un partenaire selon la règle du lot 5 ; besoins du lot 12 dans les affaires
/// (filtre par client, lien du projet créé depuis une demande d'étude, devis de vente candidats).
/// </summary>
public class CommercialPasseFichiersGelesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private sealed class SuiviEspion : ISuiviAffaires
    {
        private readonly List<EvenementPiece> _recus = [];
        public List<EvenementPiece> Recus { get { lock (_recus) return [.. _recus]; } }
        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default) { lock (_recus) _recus.Add(evenement); return Task.CompletedTask; }
    }

    [FactIntegration]
    public async Task Un_technico_commercial_cherche_un_partenaire_sans_voir_ses_coordonnees()
    {
        var nom = $"Partenaire recherché {Preparation.Lettres()}";
        await Dir.PostOk("/api/partenaires", new { type = "architecte", nature = "autre", raisonSociale = nom, telephone = "0522112233", contacts = Array.Empty<object>() });
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr));
        var r = await tc.GetOk($"/api/commercial/partenaires?q={Uri.EscapeDataString(nom)}");
        var trouve = r["items"]!.AsArray().Single(x => x!.Texte("nom") == nom)!;
        Assert.Equal("Architecte", trouve.Texte("typeLabel"));
        Assert.Null(trouve["telephone"]);
        // Sans droit d'écriture sur les fiches : refus.
        var rq = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableQualite));
        await Session.Verifier(await rq.GetAsync("/api/commercial/partenaires?q=abc"), HttpStatusCode.Forbidden, "recherche sans droit sur les fiches");
    }

    [FactIntegration]
    public async Task Les_noms_des_intervenants_d_une_ouverture_de_compte_sont_gardes()
    {
        var client = await Prep.ClientAsync();
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{client}")).Id();
        var o = await Dir.PostOk("/api/commercial/ouvertures", new { ficheId = fiche, entite = "BBR" });
        var validee = await Dir.PostOk($"/api/commercial/ouvertures/{o.Id()}/traiter", new { decision = "valider" });
        var nom = (await Dir.GetOk("/api/auth/me")).Texte("fullName");
        Assert.Equal(nom, validee.Texte("validationParNom"));
        Assert.Null(validee["revueParNom"]);
    }

    [FactIntegration]
    public async Task Un_bon_de_livraison_de_projet_previent_les_affaires()
    {
        var espion = new SuiviEspion();
        using var _ = Bd.Substituer<ISuiviAffaires>(espion);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), Entites.Bbr)).Id();
        var dalle = await Prep.DalleAsync(projet);
        await Prep.DevisValideAsync(projet);
        await Bd.FixerEtapesAsync(projet, 4);
        var bl = await Prep.BonLivraisonAsync(projet, [dalle]);
        Assert.Contains(espion.Recus, e => e.Evenement == EvenementsPiece.Livre && e.CibleId == projet && e.PieceId == bl.Id()
            && e.Source == SourcesPieces.Projets && e.Type == TypesPiece.BonLivraison);
    }

    [FactIntegration]
    public async Task La_fiche_d_un_partenaire_suit_la_regle_du_lot_5()
    {
        var architecte = (await Dir.PostOk("/api/partenaires", new { type = "architecte", nature = "autre", raisonSociale = $"Archi {Preparation.Lettres()}", contacts = Array.Empty<object>() })).Id();
        var client = await Prep.ClientAsync();
        using var scope = Bd.Api.Services.CreateScope();
        var fiches = scope.ServiceProvider.GetRequiredService<Fiches>();
        Assert.Equal("prospect", (await fiches.PourPartenaireAsync(architecte))!.Statut);
        Assert.Equal("client", (await fiches.PourPartenaireAsync(client))!.Statut);
    }

    private const string Affaires = "/api/commercial/affaires";

    private async Task<(Guid Fiche, Guid Affaire)> AffaireAsync(Guid client, Guid commercial)
    {
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{client}")).Id();
        var affaire = (await Dir.PostOk(Affaires, new { ficheId = fiche, entite = Entites.Bbr, commercialId = commercial, projet = $"Résidence {Preparation.Lettres()}", source = "terrain" })).Id();
        return (fiche, affaire);
    }

    [FactIntegration]
    public async Task La_liste_des_affaires_se_filtre_par_client_et_donne_le_partenaire()
    {
        var tc = (await (await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr))).GetOk("/api/auth/me")).Id();
        var c1 = await Prep.ClientAsync();
        var c2 = await Prep.ClientAsync();
        var (_, a1) = await AffaireAsync(c1, tc);
        var (f2, a2) = await AffaireAsync(c2, tc);
        var parPartenaire = (await Dir.GetOk($"{Affaires}?partenaireId={c1}"))["items"]!.AsArray();
        Assert.Equal(a1, Assert.Single(parPartenaire)!.Id());
        Assert.Equal(c1, parPartenaire[0]!["partenaireId"]!.GetValue<Guid>());
        var parFiche = (await Dir.GetOk($"{Affaires}?ficheId={f2}"))["items"]!.AsArray();
        Assert.Equal(a2, Assert.Single(parFiche)!.Id());
    }

    [FactIntegration]
    public async Task L_ingenieur_lie_le_projet_cree_depuis_une_demande_d_etude_et_le_commercial_est_averti()
    {
        var tcSession = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr));
        var tc = (await tcSession.GetOk("/api/auth/me")).Id();
        var chef = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.IngenieurChef));
        var client = await Prep.ClientAsync();
        var (fiche, affaire) = await AffaireAsync(client, tc);
        var projet = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();

        // Sans demande d'étude : l'affaire reste hors de portée de l'ingénieur.
        var r = await chef.PostAsync($"{Affaires}/{affaire}/liens", new { type = TypesPiece.Projet, cibleId = projet });
        Assert.True(r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{(int)r.StatusCode} reçu sans demande d'étude");

        // La demande d'étude est devenue la demande de devis (2026-12-14) : liée à l'affaire, elle ouvre toujours le lien à l'ingénieur.
        await Dir.PostOk("/api/commercial/demandes-devis", new { ficheId = fiche, affaireId = affaire, typeConstruction = "immeuble", surface = 500m, activites = new[] { "post_tension" } });
        await Session.Verifier(await chef.PostAsync($"{Affaires}/{affaire}/liens", new { type = TypesPiece.Projet, cibleId = projet }), HttpStatusCode.OK, "lien par l'ingénieur");
        var pieces = await Dir.GetOk($"{Affaires}/{affaire}/pieces");
        Assert.Contains(pieces["liens"]!.AsArray(), l => l!["cibleId"]!.GetValue<Guid>() == projet);
        var avis = (await tcSession.GetOk("/api/notifications/commercial"))["items"]!.AsArray();
        Assert.Contains(avis, x => x!.Texte("lien") == $"/commercial/affaires/{affaire}");

        // Le droit d'affectation ne lie qu'un projet.
        r = await chef.PostAsync($"{Affaires}/{affaire}/liens", new { type = TypesPiece.CommandeVente, cibleId = Guid.NewGuid() });
        Assert.True(r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{(int)r.StatusCode} reçu pour une commande");
    }

    [FactIntegration]
    public async Task Les_devis_de_vente_du_client_sont_candidats_au_lien()
    {
        var tc = (await (await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr))).GetOk("/api/auth/me")).Id();
        var client = await Prep.ClientAsync();
        var (_, affaire) = await AffaireAsync(client, tc);
        var article = await Prep.ArticleAsync(origine: "achete");
        var devis = (await Dir.PostOk("/api/negoce/devis", new
        {
            entite = Entites.Bbr, clientId = client, projetId = (Guid?)null, dateDocument = Preparation.Aujourdhui, echeance = (DateOnly?)null, notes = (string?)null,
            lignes = new[] { new { articleId = article, quantite = 2m, prixUnitaire = (decimal?)100m } },
        })).Id();
        var candidats = await Dir.GetOk($"{Affaires}/{affaire}/candidats");
        Assert.Contains(candidats["devisVente"]!.AsArray(), d => d!.Id() == devis);

        await Session.Verifier(await Dir.PostAsync($"{Affaires}/{affaire}/liens", new { type = TypesPiece.DevisVente, cibleId = devis }), HttpStatusCode.OK, "lien du devis de vente");
        candidats = await Dir.GetOk($"{Affaires}/{affaire}/candidats");
        Assert.DoesNotContain(candidats["devisVente"]!.AsArray(), d => d!.Id() == devis);
    }
}
