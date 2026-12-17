using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Numérotation côté serveur, par compteur en base, par entité et par an (BUSINESS_RULES, section 2).</summary>
public class NumerotationTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static int Annee => Preparation.Aujourdhui.Year;

    private static void Format(string prefixe, string numero) =>
        Assert.Matches(new Regex($"^{prefixe}-\\d{{5}}-{Annee}$"), numero);

    [FactIntegration]
    public async Task Factures_et_bons_de_livraison_suivent_le_compteur_de_leur_entite()
    {
        var f1 = await Prep.FactureAsync("APT");
        var g1 = await Prep.FactureAsync("BBR");
        var f2 = await Prep.FactureAsync("APT");
        var g2 = await Prep.FactureAsync("BBR");
        // BECOMAR émet sans numéro (référence interne SN), puis attribue le numéro FAC de son compteur (2026-12-17).
        foreach (var g in new[] { g1, g2 }) Format("SN", g.Texte("numero"));
        Assert.Equal(Preparation.Rang(g1.Texte("numero")) + 1, Preparation.Rang(g2.Texte("numero")));
        var origines = new[] { g1, g2 }.Select(g => g.Texte("origine")).ToArray();
        g1 = await Dir.PostOk($"/api/factures/{g1.Id()}/numeroter");
        g2 = await Dir.PostOk($"/api/factures/{g2.Id()}/numeroter");
        Assert.Equal(origines, new[] { g1, g2 }.Select(g => g.Texte("origine")).ToArray());

        foreach (var f in new[] { f1, g1, f2, g2 }) Format("FAC", f.Texte("numero"));
        Assert.Equal("APT", f1.Texte("entite"));
        Assert.Equal("BBR", g1.Texte("entite"));
        // La facture BBR émise entre deux factures APT ne consomme pas le compteur APT, et inversement.
        Assert.Equal(Preparation.Rang(f1.Texte("numero")) + 1, Preparation.Rang(f2.Texte("numero")));
        Assert.Equal(Preparation.Rang(g1.Texte("numero")) + 1, Preparation.Rang(g2.Texte("numero")));

        // Même règle pour les bons de livraison, repris dans l'origine de chaque facture.
        var bl = new[] { f1, g1, f2, g2 }.Select(f => f.Texte("origine")).ToArray();
        foreach (var b in bl) Format("BL", b);
        Assert.Equal(Preparation.Rang(bl[0]) + 1, Preparation.Rang(bl[2]));
        Assert.Equal(Preparation.Rang(bl[1]) + 1, Preparation.Rang(bl[3]));
    }

    [FactIntegration]
    public async Task Bons_d_intervention_numerotes_BI_par_entite()
    {
        await Prep.ActiviteSansDocumentsAsync("inspection");
        var client = await Prep.ClientAsync();

        async Task<(Guid Projet, List<Guid> Zones)> ServiceAsync(string entite, int zones)
        {
            var p = (await Prep.ProjetAsync(client, entite, activite: "inspection")).Id();
            var ids = new List<Guid>();
            for (var i = 0; i < zones; i++) ids.Add(await Prep.DalleAsync(p, 100, $"Zone {i + 1}"));
            await Prep.DevisValideAsync(p, prixLibre: 10000, forfait: true);
            for (var i = 0; i < zones; i++) await Prep.FaireEtapesSimplesAsync(p, i);
            return (p, ids);
        }

        async Task<string> BonAsync(Guid projet, Guid zone) =>
            (await Dir.PostOk("/api/interventions/bons", new { projetId = projet, dateLivraison = Preparation.Aujourdhui, dalleIds = new[] { zone } })).Texte("numero");

        var bbr = await ServiceAsync("BBR", 2);
        var apt = await ServiceAsync("APT", 1);
        var b1 = await BonAsync(bbr.Projet, bbr.Zones[0]);
        var a1 = await BonAsync(apt.Projet, apt.Zones[0]);
        var b2 = await BonAsync(bbr.Projet, bbr.Zones[1]);

        foreach (var n in new[] { b1, a1, b2 }) Format("BI", n);
        Assert.Equal(Preparation.Rang(b1) + 1, Preparation.Rang(b2));
    }

    [FactIntegration]
    public async Task Declarations_de_production_numerotees_PRD_par_an()
    {
        var article = await Prep.ArticleAsync();
        var d1 = (await Prep.LotConformeAsync(article, 10)).Texte("numero");
        var d2 = (await Prep.LotConformeAsync(article, 10)).Texte("numero");
        Format("PRD", d1);
        Format("PRD", d2);
        Assert.Equal(Preparation.Rang(d1) + 1, Preparation.Rang(d2));
    }

    [FactIntegration]
    public async Task Commandes_CMD_et_achats_ACH_suivent_le_compteur_de_leur_entite()
    {
        var article = await Prep.ArticleAsync(origine: "achete");
        var client = await Prep.ClientAsync();
        var fournisseur = await Prep.FournisseurAsync();

        async Task<string> CommandeAsync(string entite) =>
            (await Dir.PostOk("/api/negoce/commandes", new
            {
                entite, clientId = client, projetId = (Guid?)null, dateDocument = Preparation.Aujourdhui, echeance = (DateOnly?)null, notes = (string?)null,
                lignes = new[] { new { articleId = article, quantite = 5m, prixUnitaire = (decimal?)100m } },
            })).Texte("numero");

        async Task<string> AchatAsync(string entite) =>
            (await Dir.PostOk("/api/negoce/achats", new
            {
                entite, fournisseurId = fournisseur, dateCommande = Preparation.Aujourdhui, notes = (string?)null,
                lignes = new[] { new { articleId = article, quantite = 5m, prixUnitaire = (decimal?)50m } },
            })).Texte("numero");

        var c1 = await CommandeAsync("APT");
        var k1 = await CommandeAsync("BBR");
        var c2 = await CommandeAsync("APT");
        var k2 = await CommandeAsync("BBR");
        foreach (var n in new[] { c1, k1, c2, k2 }) Format("CMD", n);
        Assert.Equal(Preparation.Rang(c1) + 1, Preparation.Rang(c2));
        Assert.Equal(Preparation.Rang(k1) + 1, Preparation.Rang(k2));

        var a1 = await AchatAsync("BBR");
        var h1 = await AchatAsync("APT");
        var a2 = await AchatAsync("BBR");
        var h2 = await AchatAsync("APT");
        foreach (var n in new[] { a1, h1, a2, h2 }) Format("ACH", n);
        Assert.Equal(Preparation.Rang(a1) + 1, Preparation.Rang(a2));
        Assert.Equal(Preparation.Rang(h1) + 1, Preparation.Rang(h2));
    }
}
