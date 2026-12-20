using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Synthèse (décidée le 2026-12-17) : états calculés depuis les contrats, recoupés avec la fiche projet, imprimés et exportés ; accès réservé.</summary>
public class SyntheseTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static DateOnly J => DateOnly.FromDateTime(DateTime.UtcNow);

    private static JsonArray Lignes(JsonNode etat, int section = 0) => etat["sections"]![section]!["lignes"]!.AsArray();
    private static JsonNode V(JsonNode ligne) => ligne["valeurs"]!;

    [FactIntegration]
    public async Task Les_etats_d_un_client_se_calculent_et_chaque_etat_s_imprime_et_s_exporte()
    {
        var client = await Prep.ClientAsync();
        // Projet 1 : livré, facturé, réglé en partie (un virement et un effet non échu).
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
        await Dir.PostOk($"/api/projets/{p1.Id()}/paiements", new
        {
            datePaiement = J, mode = "effet", reference = "LCN-1", banque = "Banque", echeanceEffet = (DateOnly?)J.AddDays(20),
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = d1[1], montant = 500m } },
        });
        // Projet 2 : livré, pas facturé. Projet 3 (BECOMAR) : commandé, rien de livré.
        var (p2, _, d2) = await Prep.ProjetLivrableAsync(Entites.Apt, client);
        var bl2 = await Prep.BonLivraisonAsync(p2.Id(), d2);
        var (p3, _, _) = await Prep.ProjetLivrableAsync(Entites.Bbr, client);

        // Reste dû et encaissé du projet 1 : les mêmes que la situation financière de la fiche projet.
        var situation = await Dir.GetOk($"/api/factures/situation?projetId={p1.Id()}");
        var projets = await Dir.GetOk($"/api/synthese/etats/projets?client={client}");
        Assert.Equal(3, Lignes(projets).Count);
        var l1 = V(Lignes(projets).Single(l => V(l!).Texte("code") == p1.Texte("code"))!);
        Assert.Equal(situation.Nombre("resteDu"), l1.Nombre("reste"));
        Assert.Equal(situation.Nombre("encaisse"), l1.Nombre("encaisse"));
        Assert.Equal(1000m, l1.Nombre("encaisse"));
        Assert.Equal(situation.Nombre("commande"), l1.Nombre("commande"));
        Assert.Equal(situation.Nombre("facture"), l1.Nombre("facture"));

        // Filtre de société : le projet BECOMAR seul.
        var bbr = await Dir.GetOk($"/api/synthese/etats/projets?client={client}&entite=BBR");
        Assert.Equal(p3.Texte("code"), V(Assert.Single(Lignes(bbr))!).Texte("code"));

        // Non livrés : le projet 3 seulement.
        var nonLivres = Lignes(await Dir.GetOk($"/api/synthese/etats/non-livres?client={client}"));
        Assert.Equal(p3.Texte("code"), V(Assert.Single(nonLivres)!).Texte("code"));

        // Livrés non facturés : le bon du projet 2, valorisé au prix net du devis.
        var bons = Lignes(await Dir.GetOk($"/api/synthese/etats/livres-non-factures?client={client}"));
        var b = V(Assert.Single(bons)!);
        Assert.Equal(bl2.Texte("numero"), b.Texte("numero"));
        Assert.True(b.Nombre("ht") > 0);

        // Factures non soldées (ancien lien « factures-non-reglees ») : la facture du projet 1, au TTC moins le virement ; l'effet non échu reste dû
        // et se montre à part ; « Montant solde >= » au-delà du solde l'écarte.
        var factures = Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-reglees?client={client}"));
        var f = V(Assert.Single(factures)!);
        Assert.Equal(facture.Texte("numero"), f.Texte("numero"));
        Assert.Equal(facture.Nombre("totalTTC") - 1000m, f.Nombre("solde"));
        Assert.Equal(500m, f.Nombre("effets"));
        Assert.Equal(situation.Nombre("resteSurFactures"), f.Nombre("solde"));
        Assert.Equal(20m, f.Nombre("tva"));
        var solde = f.Nombre("solde").ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-soldees?client={client}&solde={solde}")));
        Assert.Empty(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-soldees?client={client}&solde={f.Nombre("solde") + 1}")));

        // Produits livrés : une ligne par dalle des deux bons, au montant des bons.
        var produits = Lignes(await Dir.GetOk($"/api/synthese/etats/produits-livres?client={client}"));
        Assert.Equal(d1.Count + d2.Count, produits.Count);
        Assert.All(produits, l => Assert.Equal("m²", V(l!).Texte("mesure")));
        var listeBl = Lignes(await Dir.GetOk($"/api/synthese/etats/liste-bl?client={client}"));
        Assert.Equal(listeBl.Sum(l => V(l!).Nombre("ht")), produits.Sum(l => V(l!).Nombre("ht")));
        // BL facturés non réglés : le bon du projet 1, avec sa facture et son solde.
        var blNonRegles = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/bl-factures-non-regles?client={client}")))!);
        Assert.Equal((bl1.Texte("numero"), facture.Texte("numero")), (blNonRegles.Texte("numero"), blNonRegles.Texte("facture")));
        // Produits facturés : les dalles de la facture du projet 1.
        Assert.Equal(d1.Count, Lignes(await Dir.GetOk($"/api/synthese/etats/produits-factures?client={client}")).Count);
        // Relevé : facture au débit, virement au crédit, l'effet non échu attend son échéance.
        var releve = Lignes(await Dir.GetOk($"/api/synthese/etats/releve-clients?client={client}"));
        var totalReleve = V(releve.Single(l => l!["genre"]?.GetValue<string>() == "sous-total")!);
        Assert.Equal(facture.Nombre("totalTTC") - 1000m, totalReleve.Nombre("solde"));
        // Groupage par client : un sous-total après les lignes du client.
        var groupe = Lignes(await Dir.GetOk($"/api/synthese/etats/liste-bl?client={client}&groupage=1"));
        Assert.Equal("sous-total", groupe[^1]!["genre"]!.GetValue<string>());

        // Effets à échoir et règlements de la période.
        Assert.Equal(500m, V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/effets-a-echoir?client={client}")))!).Nombre("montant"));
        Assert.Equal(2, Lignes(await Dir.GetOk($"/api/synthese/etats/reglements?client={client}")).Count);

        // Fiche du client : ses trois projets et la facture ouverte ; fiche du projet 1.
        var fiche = await Dir.GetOk($"/api/synthese/etats/fiche-client?client={client}");
        Assert.Equal(3, Lignes(fiche, 0).Count);
        Assert.Single(Lignes(fiche, 1));
        var ficheProjet = await Dir.GetOk($"/api/synthese/etats/fiche-projet?projet={p1.Id()}");
        Assert.Equal(2, Lignes(ficheProjet, 1).Count);

        // Une fiche sans son client est refusée avec un message.
        var sans = await Dir.GetAsync("/api/synthese/etats/fiche-client");
        await Session.Verifier(sans, HttpStatusCode.Conflict, "fiche sans client");
        Assert.Contains("client", await Session.Message(sans));

        // Chaque état du catalogue se calcule, s'imprime en PDF et s'exporte en Excel.
        var catalogue = await Dir.GetOk("/api/synthese/etats");
        var codes = catalogue["themes"]!.AsArray().SelectMany(t => t!["etats"]!.AsArray().Select(e => e!.Texte("code"))).ToList();
        Assert.Equal(26, codes.Count);
        Assert.Contains(catalogue["themes"]![0]!["etats"]![0]!["criteres"]!.AsArray(), c => c!.GetValue<string>() == "periode");
        foreach (var code in codes)
        {
            var q = code switch { "fiche-client" => $"?client={client}", "fiche-projet" => $"?projet={p1.Id()}", _ => "?du=2026-01-01" };
            await Dir.GetOk($"/api/synthese/etats/{code}{q}");
            // Toutes les cases cochées : chaque état les prend ou les ignore sans erreur.
            await Dir.GetOk($"/api/synthese/etats/{code}{q}&detail=1&groupage=1&parProduit=1&triLiv=1&surface=1&solde=0&confirme=oui");
            var pdf = await Dir.GetAsync($"/api/synthese/etats/{code}/pdf{q}&entite=APT&tri=montant&sens=desc");
            await Session.Verifier(pdf, HttpStatusCode.OK, $"PDF de {code}");
            var octets = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(octets[..4]));
            // Aperçus facultatifs, pour relire la mise en page avec des données réelles.
            if (Environment.GetEnvironmentVariable("PROGIX_APERCUS_PDF") is { Length: > 0 } dossier) await File.WriteAllBytesAsync(Path.Combine(dossier, $"api-{code}.pdf"), octets);
            var xlsx = await Dir.GetAsync($"/api/synthese/etats/{code}/excel{q}");
            await Session.Verifier(xlsx, HttpStatusCode.OK, $"Excel de {code}");
            Assert.Equal("PK", System.Text.Encoding.ASCII.GetString((await xlsx.Content.ReadAsByteArrayAsync())[..2]));
        }
        await Dir.GetOk("/api/synthese/references");
    }

    [FactIntegration]
    public async Task La_synthese_est_refusee_aux_autres_fonctions()
    {
        foreach (var role in new[] { Roles.Ingenieur, Roles.Administrateur, Roles.AgentCommercial })
        {
            var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
            foreach (var chemin in new[] { "/api/synthese/etats", "/api/synthese/references", "/api/synthese/etats/reglements", "/api/synthese/etats/reglements/pdf",
                         "/api/synthese/etats/balance-agee/excel", "/api/synthese/etats/factures-non-soldees", "/api/synthese/etats/produits-livres/pdf",
                         "/api/synthese/etats/releve-clients/excel" })
                await Session.Verifier(await s.GetAsync(chemin), HttpStatusCode.Forbidden, $"{chemin} pour {role}");
        }
        foreach (var role in new[] { Roles.ChefProjet, Roles.ResponsableAdministratif })
        {
            var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
            await s.GetOk("/api/synthese/etats");
            await s.GetOk("/api/synthese/etats/balance-agee");
            await s.GetOk("/api/synthese/etats/factures-non-soldees");
        }
    }
}
