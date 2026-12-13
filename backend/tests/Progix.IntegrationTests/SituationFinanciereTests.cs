using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Situation financière d'un projet : commandé (devis validés TTC), facturé, encaissé, reste dû, reste à facturer.</summary>
public class SituationFinanciereTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task La_situation_d_un_projet_additionne_devis_valide_facture_et_encaissement_partiel()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var pid = p.Id();

        // Devis validé seul : tout est commandé, rien n'est facturé ni encaissé.
        var avant = await Dir.GetOk($"/api/factures/situation?projetId={pid}");
        var commande = avant.Nombre("commande");
        Assert.True(commande > 0);
        Assert.Equal(0m, avant.Nombre("facture"));
        Assert.Equal(0m, avant.Nombre("encaisse"));
        Assert.Equal(commande, avant.Nombre("resteDu"));
        Assert.Equal(commande, avant.Nombre("resteAFacturer"));

        // Facture du bon de livraison, puis encaissement partiel de 1 000 DH par virement.
        var bl = await Prep.BonLivraisonAsync(pid, dalles);
        var r = await Prep.CreerFactureAsync(Dir, pid, [bl.Id()]);
        await Session.Verifier(r, System.Net.HttpStatusCode.OK, "création de la facture");
        var facture = System.Text.Json.Nodes.JsonNode.Parse(await r.Content.ReadAsStringAsync())!.Nombre("totalTTC");
        Assert.True(facture > 1000);
        await Dir.PostOk($"/api/projets/{pid}/paiements", new
        {
            datePaiement = Preparation.Aujourdhui, mode = "virement", reference = "VIR-TEST", banque = (string?)null, echeanceEffet = (DateOnly?)null,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = dalles[0], montant = 1000m } },
        });

        var s = await Dir.GetOk($"/api/factures/situation?projetId={pid}");
        Assert.Equal(commande, s.Nombre("commande"));
        Assert.Equal(facture, s.Nombre("facture"));
        Assert.Equal(0m, s.Nombre("avoirs"));
        Assert.Equal(1000m, s.Nombre("encaisse"));
        Assert.Equal(commande - 1000m, s.Nombre("resteDu"));
        Assert.Equal(Math.Max(0, commande - facture), s.Nombre("resteAFacturer"));
        Assert.Equal(facture - 1000m, s.Nombre("resteSurFactures"));
    }
}
