using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Synthèse (2026-12-17), refaite en Centre d'infos (2026-12-20) : états calculés depuis les contrats, recoupés avec la fiche projet, ventes directes et
/// stock du négoce, imprimés et exportés ; droit réservé ; société imposée à un compte limité.
/// </summary>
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

        // Reste dû et encaissé du projet 1 (ancien lien « projets ») : les mêmes que la situation financière de la fiche projet.
        var situation = await Dir.GetOk($"/api/factures/situation?projetId={p1.Id()}");
        var projets = await Dir.GetOk($"/api/synthese/etats/projets?client={client}");
        Assert.Equal("liste-projets", projets.Texte("code"));
        Assert.Equal(3, Lignes(projets).Count);
        var l1 = V(Lignes(projets).Single(l => V(l!).Texte("code") == p1.Texte("code"))!);
        Assert.Equal(situation.Nombre("resteDu"), l1.Nombre("reste"));
        Assert.Equal(1000m, l1.Nombre("encaisse"));
        Assert.Equal("Post-tension", l1.Texte("activite"));

        // Filtre de société : le projet BECOMAR seul.
        var bbr = await Dir.GetOk($"/api/synthese/etats/liste-projets?client={client}&entite=BBR");
        Assert.Equal(p3.Texte("code"), V(Assert.Single(Lignes(bbr))!).Texte("code"));

        // Non livrés : le projet 3 seulement.
        var nonLivres = Lignes(await Dir.GetOk($"/api/synthese/etats/non-livres?client={client}"));
        Assert.Equal(p3.Texte("code"), V(Assert.Single(nonLivres)!).Texte("code"));

        // BL non facturés (ancien lien « livres-non-factures ») : le bon du projet 2, valorisé au prix net du devis.
        var b = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/livres-non-factures?client={client}")))!);
        Assert.Equal(bl2.Texte("numero"), b.Texte("numero"));
        Assert.True(b.Nombre("ht") > 0);

        // Factures non soldées (ancien lien « factures-non-reglees ») : la facture du projet 1, au TTC moins le virement ; l'effet non échu reste dû
        // et se montre à part ; « Montant solde >= » au-delà du solde l'écarte.
        var f = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-reglees?client={client}")))!);
        Assert.Equal(facture.Texte("numero"), f.Texte("numero"));
        Assert.Equal(facture.Nombre("totalTTC") - 1000m, f.Nombre("solde"));
        Assert.Equal(500m, f.Nombre("effets"));
        Assert.Equal(situation.Nombre("resteSurFactures"), f.Nombre("solde"));
        var solde = f.Nombre("solde").ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-soldees?client={client}&solde={solde}")));
        Assert.Empty(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-soldees?client={client}&solde={f.Nombre("solde") + 1}")));

        // Produits livrés : une ligne par dalle des deux bons, au montant des bons, à la surface imprimée sur le bon.
        var produits = Lignes(await Dir.GetOk($"/api/synthese/etats/produits-livres?client={client}"));
        Assert.Equal(d1.Count + d2.Count, produits.Count);
        Assert.All(produits, l => Assert.Equal("m²", V(l!).Texte("mesure")));
        var listeBl = Lignes(await Dir.GetOk($"/api/synthese/etats/liste-bl?client={client}"));
        Assert.Equal(listeBl.Sum(l => V(l!).Nombre("ht")), produits.Sum(l => V(l!).Nombre("ht")));
        var blNonRegles = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/bl-factures-non-regles?client={client}")))!);
        Assert.Equal((bl1.Texte("numero"), facture.Texte("numero")), (blNonRegles.Texte("numero"), blNonRegles.Texte("facture")));
        Assert.Equal(d1.Count, Lignes(await Dir.GetOk($"/api/synthese/etats/produits-factures?client={client}")).Count);
        // Relevé : facture au débit, virement au crédit, l'effet non échu attend son échéance.
        var releve = Lignes(await Dir.GetOk($"/api/synthese/etats/releve-clients?client={client}"));
        Assert.Equal(facture.Nombre("totalTTC") - 1000m, V(releve.Single(l => l!["genre"]?.GetValue<string>() == "sous-total")!).Nombre("solde"));
        var groupe = Lignes(await Dir.GetOk($"/api/synthese/etats/liste-bl?client={client}&groupage=1"));
        Assert.Equal("sous-total", groupe[^1]!["genre"]!.GetValue<string>());
        // Règlements (ancien lien « reglements ») : le virement et l'effet ; détail : la facture des dalles réglées.
        Assert.Equal(2, Lignes(await Dir.GetOk($"/api/synthese/etats/reglements?client={client}")).Count);
        Assert.All(Lignes(await Dir.GetOk($"/api/synthese/etats/detail-reglements-factures?client={client}")),
            l => Assert.Equal(facture.Texte("numero"), V(l!).Texte("factures")));
        // Commandés non soldés (ancien lien « carnet ») : le projet 2 (à facturer) et le projet 3 (à livrer) ; le projet 1 est livré et facturé.
        var carnet = Lignes(await Dir.GetOk($"/api/synthese/etats/carnet?client={client}"));
        Assert.Equal([p2.Texte("code"), p3.Texte("code")], carnet.Select(l => V(l!).Texte("code")).Order());

        // Fiche du client : ses trois projets et la facture ouverte.
        var fiche = await Dir.GetOk($"/api/synthese/etats/fiche-client?client={client}");
        Assert.Equal(3, Lignes(fiche, 0).Count);
        Assert.Single(Lignes(fiche, 1));

        // Une fiche sans son client est refusée avec un message.
        var sans = await Dir.GetAsync("/api/synthese/etats/fiche-client");
        await Session.Verifier(sans, HttpStatusCode.Conflict, "fiche sans client");
        Assert.Contains("client", await Session.Message(sans));

        // Chaque état du catalogue se calcule (toutes les cases cochées), s'imprime en PDF et s'exporte en Excel.
        var catalogue = await Dir.GetOk("/api/synthese/etats");
        var codes = catalogue["themes"]!.AsArray().SelectMany(t => t!["etats"]!.AsArray().Select(e => e!.Texte("code"))).ToList();
        Assert.Equal(36, codes.Count);
        Assert.Contains(catalogue["themes"]![0]!["etats"]![0]!["criteres"]!.AsArray(), c => c!.GetValue<string>() == "activite");
        Assert.Equal("produits-stock", catalogue["remplaces"]!["stock"]!.GetValue<string>());
        foreach (var code in codes)
        {
            var q = code switch { "fiche-client" => $"?client={client}", "fiche-projet" => $"?projet={p1.Id()}", _ => "?du=2026-01-01" };
            await Dir.GetOk($"/api/synthese/etats/{code}{q}");
            await Dir.GetOk($"/api/synthese/etats/{code}{q}&detail=1&groupage=1&parProduit=1&triLiv=1&surface=1&solde=0&confirme=oui&activite=post_tension&mesure=m²");
            var pdf = await Dir.GetAsync($"/api/synthese/etats/{code}/pdf{q}&entite=APT&tri=montant&sens=desc");
            await Session.Verifier(pdf, HttpStatusCode.OK, $"PDF de {code}");
            var octets = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(octets[..4]));
            if (Environment.GetEnvironmentVariable("PROGIX_APERCUS_PDF") is { Length: > 0 } dossier) await File.WriteAllBytesAsync(Path.Combine(dossier, $"api-{code}.pdf"), octets);
            var xlsx = await Dir.GetAsync($"/api/synthese/etats/{code}/excel{q}");
            await Session.Verifier(xlsx, HttpStatusCode.OK, $"Excel de {code}");
            Assert.Equal("PK", System.Text.Encoding.ASCII.GetString((await xlsx.Content.ReadAsByteArrayAsync())[..2]));
        }
        var refs = await Dir.GetOk("/api/synthese/references");
        Assert.Contains(refs["mesures"]!.AsArray(), m => m!.GetValue<string>() == "m²");
        Assert.Contains(refs["activites"]!.AsArray(), a => a!.Texte("code") == "vente_directe");
    }

    [FactIntegration]
    public async Task Les_ventes_directes_et_le_stock_du_negoce_alimentent_les_etats_de_l_ancien_logiciel()
    {
        var client = await Prep.ClientAsync();
        var article = await Prep.ArticleAsync(origine: "achete");
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "entree", 100), HttpStatusCode.OK, "entrée en stock BBR");
        var commande = await Dir.PostOk("/api/negoce/commandes", new
        {
            entite = "BBR", clientId = client, projetId = (Guid?)null, dateDocument = J, echeance = (DateOnly?)null, notes = (string?)null,
            lignes = new[] { new { articleId = article, quantite = 10m, prixUnitaire = (decimal?)100m } },
        });
        var ligne = (await Dir.GetOk($"/api/negoce/commandes/{commande.Id()}"))["lignes"]!.AsArray()[0]!.Id();
        var bl = await Dir.PostOk("/api/negoce/livraisons", new { commandeId = commande.Id(), dateDocument = J, notes = (string?)null, lignes = new[] { new { ligneId = ligne, quantite = 10m } } });
        // Bon livré, pas encore facturé : il figure dans les BL non facturés.
        Assert.Contains(Lignes(await Dir.GetOk($"/api/synthese/etats/bl-non-factures?client={client}")), l => V(l!).Texte("numero") == bl.Texte("numero"));
        var facture = await Dir.PostOk("/api/negoce/factures", new
        {
            commandeId = commande.Id(), dateDocument = J, echeance = J.AddDays(30), notes = (string?)null, lignes = new[] { new { ligneId = ligne, quantite = 10m } },
        });
        await Dir.PostOk("/api/negoce/encaissements", new { factureId = facture.Id(), date = J, montant = 200m, mode = "virement", reference = (string?)null, notes = (string?)null });

        // Liste des factures et factures non soldées : la vente directe, sans projet, au solde dû de la facture du négoce.
        var reste = (await Dir.GetOk($"/api/negoce/factures/{facture.Id()}")).Nombre("reste");
        var fv = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/factures-non-soldees?client={client}&activite=vente_directe")))!);
        Assert.Equal((facture.Texte("numero"), reste), (fv.Texte("numero"), fv.Nombre("solde")));
        Assert.Equal("Vente directe", V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/liste-factures?client={client}")))!).Texte("projet"));
        // Produits facturés et livrés : l'article, sa mesure et sa famille.
        var pf = V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/produits-factures?client={client}")))!);
        Assert.Equal((10m, 1000m, "m²"), (pf.Nombre("quantite"), pf.Nombre("ht"), pf.Texte("mesure")));
        Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/produits-livres?client={client}")));
        Assert.DoesNotContain(Lignes(await Dir.GetOk($"/api/synthese/etats/bl-non-factures?client={client}")), l => V(l!).Texte("numero") == bl.Texte("numero"));
        // Règlements : le virement de la vente directe, rattaché à sa facture.
        Assert.Equal(facture.Texte("numero"), V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/detail-reglements-factures?client={client}")))!).Texte("factures"));
        Assert.Equal(reste, V(Lignes(await Dir.GetOk($"/api/synthese/etats/releve-clients?client={client}"))[^1]!).Nombre("solde"));

        // Stock : l'article en stock chez BECOMAR (100 entrés, 10 livrés), l'entrée saisie ; la livraison n'est pas une sortie hors-ventes.
        var code = (await Dir.GetOk($"/api/negoce/articles/{article}"))["article"]!.Texte("code");
        var enStock = V(Lignes(await Dir.GetOk($"/api/synthese/etats/produits-stock?entite=BBR&produit={code}")).Single()!);
        Assert.Equal(90m, enStock.Nombre("quantite"));
        Assert.Contains(Lignes(await Dir.GetOk($"/api/synthese/etats/entrees-stock?produit={code}")), l => V(l!).Nombre("quantite") == 100m);
        Assert.Empty(Lignes(await Dir.GetOk($"/api/synthese/etats/sorties-hors-ventes?produit={code}")));
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "sortie", 5), HttpStatusCode.OK, "sortie saisie");
        Assert.Equal(5m, V(Assert.Single(Lignes(await Dir.GetOk($"/api/synthese/etats/sorties-hors-ventes?produit={code}")))!).Nombre("quantite"));
        // Rupture : l'article n'a aucun stock chez AFRICA PT.
        Assert.Contains(Lignes(await Dir.GetOk($"/api/synthese/etats/produits-rupture?produit={code}")), l => V(l!).Texte("entite") == Entites.Apt);
    }

    [FactIntegration]
    public async Task La_synthese_est_refusee_aux_autres_fonctions_et_un_compte_limite_ne_voit_que_sa_societe()
    {
        var ingenieur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        foreach (var chemin in new[] { "/api/synthese/etats", "/api/synthese/references", "/api/synthese/etats/reglements", "/api/synthese/etats/reglements/pdf",
                     "/api/synthese/etats/factures-non-soldees", "/api/synthese/etats/produits-livres/pdf", "/api/synthese/etats/releve-clients/excel" })
            await Session.Verifier(await ingenieur.GetAsync(chemin), HttpStatusCode.Forbidden, $"{chemin} pour un ingénieur");
        var commercial = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial));
        await Session.Verifier(await commercial.GetAsync("/api/synthese/etats/balance-agee"), HttpStatusCode.Forbidden, "balance pour le directeur commercial");

        var chef = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet));
        await chef.GetOk("/api/synthese/etats");
        await chef.GetOk("/api/synthese/etats/factures-non-soldees");

        var (apt, _, _) = await Prep.ProjetLivrableAsync(Entites.Apt);
        var (bbr, _, _) = await Prep.ProjetLivrableAsync(Entites.Bbr);
        await Prep.FactureAsync(Entites.Apt);
        await Prep.FactureAsync(Entites.Bbr);
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif, Entites.Bbr));
        foreach (var chemin in new[] { "/api/synthese/etats/projets", "/api/synthese/etats/liste-projets?entite=APT" })
        {
            var etat = await limite.GetOk(chemin);
            Assert.Equal(Entites.Bbr, etat.Texte("entite"));
            Assert.All(Lignes(etat), l => Assert.Equal(Entites.Bbr, V(l!).Texte("entite")));
            Assert.Contains(Lignes(etat), l => V(l!).Texte("code") == bbr.Texte("code"));
        }
        // Les listes de pièces aussi : factures, produits livrés, relevé (sans critère Société, la société imposée s'applique quand même).
        foreach (var code in new[] { "liste-factures?entite=APT", "produits-livres", "liste-reglements", "factures-non-soldees" })
            Assert.All(Lignes(await limite.GetOk($"/api/synthese/etats/{code}")), l => Assert.Equal(Entites.Bbr, V(l!).Texte("entite")));
        Assert.All(Lignes(await limite.GetOk("/api/synthese/etats/releve-clients")).Where(l => l!["genre"] is null),
            l => Assert.Equal(Entites.Bbr, V(l!).Texte("entite")));
        var refs = await limite.GetOk("/api/synthese/references");
        Assert.All(refs["projets"]!.AsArray(), p => Assert.Equal(Entites.Bbr, p!.Texte("entite")));
        Assert.Equal(Entites.Bbr, Assert.Single(refs["entites"]!.AsArray())!.Texte("code"));
        var refus = await limite.GetAsync($"/api/synthese/etats/fiche-projet?projet={apt.Id()}");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "fiche d'un projet APT pour un compte BBR");
        Assert.Equal(RefusEntite.MessageProjet(Entites.Apt, Entites.Bbr), await Session.Message(refus));
    }
}
