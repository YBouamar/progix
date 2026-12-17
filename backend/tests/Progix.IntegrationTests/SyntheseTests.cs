using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Synthèse (décidée le 2026-12-17) : états calculés depuis les contrats, imprimés et exportés ; droit réservé ; société imposée.</summary>
public class SyntheseTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static DateOnly J => DateOnly.FromDateTime(DateTime.UtcNow);

    private static JsonArray Lignes(JsonNode etat, int section = 0) => etat["sections"]![section]!["lignes"]!.AsArray();
    private static JsonNode V(JsonNode ligne) => ligne["valeurs"]!;

    [FactIntegration]
    public async Task Les_etats_d_un_client_se_calculent_et_chaque_etat_s_imprime_et_s_exporte()
    {
        var client = await Prep.ClientAsync();
        // Projet 1 : livré, facturé, réglé en partie.
        var (p1, _, d1) = await Prep.ProjetLivrableAsync(Entites.Apt, client, 2);
        var bl1 = await Prep.BonLivraisonAsync(p1.Id(), d1);
        var r = await Prep.CreerFactureAsync(Dir, p1.Id(), [bl1.Id()]);
        await Session.Verifier(r, HttpStatusCode.OK, "facture du projet 1");
        var facture = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        await Dir.PostOk($"/api/projets/{p1.Id()}/paiements", new
        {
            datePaiement = J, mode = "virement", reference = "VIR-SYN", banque = (string?)null, echeanceEffet = (DateOnly?)null,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = d1[0], montant = 1000m } },
        });
        // Projet 2 : livré, pas facturé. Projet 3 (BECOMAR) : commandé, rien de livré.
        var (p2, _, d2) = await Prep.ProjetLivrableAsync(Entites.Apt, client);
        var bl2 = await Prep.BonLivraisonAsync(p2.Id(), d2);
        var (p3, _, _) = await Prep.ProjetLivrableAsync(Entites.Bbr, client);

        // Reste dû du projet 1 : le même que la situation financière de la fiche projet.
        var situation = await Dir.GetOk($"/api/factures/situation?projetId={p1.Id()}");
        var projets = await Dir.GetOk($"/api/synthese/etats/projets?client={client}");
        var l1 = V(Lignes(projets).Single(l => V(l!).Texte("code") == p1.Texte("code"))!);
        Assert.Equal(situation.Nombre("resteDu"), l1.Nombre("reste"));
        Assert.Equal(1000m, l1.Nombre("encaisse"));
        Assert.Equal(3, Lignes(projets).Count);

        // Non livrés : le projet 3 seulement.
        var nonLivres = Lignes(await Dir.GetOk($"/api/synthese/etats/non-livres?client={client}"));
        Assert.Equal(p3.Texte("code"), V(Assert.Single(nonLivres)!).Texte("code"));

        // Livrés non facturés : le bon du projet 2.
        var bons = Lignes(await Dir.GetOk($"/api/synthese/etats/livres-non-factures?client={client}"));
        Assert.Equal(bl2.Texte("numero"), V(Assert.Single(bons)!).Texte("numero"));

        // Factures non réglées : la facture du projet 1, au reste TTC moins le règlement.
        var factures = Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-reglees?client={client}"));
        var f = V(Assert.Single(factures)!);
        Assert.Equal(facture.Texte("numero"), f.Texte("numero"));
        Assert.Equal(facture.Nombre("totalTTC") - 1000m, f.Nombre("reste"));

        // Fiche du client : ses trois projets et la facture ouverte.
        var fiche = await Dir.GetOk($"/api/synthese/etats/fiche-client?client={client}");
        Assert.Equal(3, Lignes(fiche, 0).Count);
        Assert.Single(Lignes(fiche, 1));

        // Une fiche sans son client est refusée avec un message.
        var sans = await Dir.GetAsync("/api/synthese/etats/fiche-client");
        await Session.Verifier(sans, HttpStatusCode.Conflict, "fiche sans client");
        Assert.Contains("client", await Session.Message(sans));

        // Chaque état du catalogue se calcule, s'imprime en PDF et s'exporte en Excel.
        var catalogue = await Dir.GetOk("/api/synthese/etats");
        var codes = catalogue["themes"]!.AsArray().SelectMany(t => t!["etats"]!.AsArray().Select(e => e!.Texte("code"))).ToList();
        Assert.Equal(20, codes.Count);
        foreach (var code in codes)
        {
            var q = code switch { "fiche-client" => $"?client={client}", "fiche-projet" => $"?projet={p1.Id()}", _ => "?du=2026-01-01" };
            await Dir.GetOk($"/api/synthese/etats/{code}{q}");
            var pdf = await Dir.GetAsync($"/api/synthese/etats/{code}/pdf{q}&entite=APT&tri=montant&sens=desc");
            await Session.Verifier(pdf, HttpStatusCode.OK, $"PDF de {code}");
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));
            var xlsx = await Dir.GetAsync($"/api/synthese/etats/{code}/excel{q}");
            await Session.Verifier(xlsx, HttpStatusCode.OK, $"Excel de {code}");
            Assert.Equal("PK", System.Text.Encoding.ASCII.GetString((await xlsx.Content.ReadAsByteArrayAsync())[..2]));
        }
    }

    [FactIntegration]
    public async Task La_synthese_est_refusee_aux_autres_fonctions_et_un_compte_limite_ne_voit_que_sa_societe()
    {
        var ingenieur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        foreach (var chemin in new[] { "/api/synthese/etats", "/api/synthese/references", "/api/synthese/etats/reglements", "/api/synthese/etats/reglements/pdf" })
            await Session.Verifier(await ingenieur.GetAsync(chemin), HttpStatusCode.Forbidden, $"{chemin} pour un ingénieur");
        var commercial = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial));
        await Session.Verifier(await commercial.GetAsync("/api/synthese/etats/balance-agee"), HttpStatusCode.Forbidden, "balance pour le directeur commercial");

        var chef = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet));
        await chef.GetOk("/api/synthese/etats");

        var (apt, _, _) = await Prep.ProjetLivrableAsync(Entites.Apt);
        var (bbr, _, _) = await Prep.ProjetLivrableAsync(Entites.Bbr);
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif, Entites.Bbr));
        foreach (var chemin in new[] { "/api/synthese/etats/projets", "/api/synthese/etats/projets?entite=APT" })
        {
            var etat = await limite.GetOk(chemin);
            Assert.Equal(Entites.Bbr, etat.Texte("entite"));
            Assert.All(Lignes(etat), l => Assert.Equal(Entites.Bbr, V(l!).Texte("entite")));
            Assert.Contains(Lignes(etat), l => V(l!).Texte("code") == bbr.Texte("code"));
        }
        Assert.All((await limite.GetOk("/api/synthese/references"))["projets"]!.AsArray(), p => Assert.Equal(Entites.Bbr, p!.Texte("entite")));
        var refus = await limite.GetAsync($"/api/synthese/etats/fiche-projet?projet={apt.Id()}");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "fiche d'un projet APT pour un compte BBR");
        Assert.Equal(RefusEntite.MessageProjet(Entites.Apt, Entites.Bbr), await Session.Message(refus));
    }
}
