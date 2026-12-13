using System.Net;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Stock tenu par entité, et cession automatique de BECOMAR à AFRICA PT à la livraison d'un projet APT (décidé le 2026-12-12).</summary>
public class StockEntitesTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Une_sortie_de_stock_BBR_ne_touche_pas_le_stock_APT()
    {
        var article = await Prep.ArticleAsync();
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "entree", 100), HttpStatusCode.OK, "entrée BBR");
        await Session.Verifier(await Prep.MouvementAsync(article, "APT", "entree", 50), HttpStatusCode.OK, "entrée APT");
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "sortie", 30), HttpStatusCode.OK, "sortie BBR");

        Assert.Equal(70m, await Prep.StockAsync("BBR", article));
        Assert.Equal(50m, await Prep.StockAsync("APT", article));

        // Le stock de l'autre société ne couvre pas une sortie : refus, rien ne bouge.
        await Session.Verifier(await Prep.MouvementAsync(article, "APT", "sortie", 60), HttpStatusCode.Conflict, "sortie APT au-delà de son stock");
        Assert.Equal(50m, await Prep.StockAsync("APT", article));
        Assert.Equal(70m, await Prep.StockAsync("BBR", article));
    }

    [FactIntegration]
    public async Task La_livraison_d_un_projet_APT_depuis_le_stock_BBR_cree_la_cession()
    {
        const decimal prixBbr = 380m, surface = 40m;
        var article = await Prep.ArticleAsync(prixBbr: prixBbr);
        await Prep.ActiviteSansDocumentsAsync("dalles_alveolees", article);
        await Prep.LotConformeAsync(article, 100);
        Assert.Equal(100m, await Prep.StockAsync("BBR", article));

        var fiche = (await Dir.GetOk("/api/partenaires?q=AFRICA&pageSize=20"))["items"]!.AsArray()
            .First(p => p!["entiteGroupe"]?.GetValue<string>() == "APT")!.Id();
        var commandesAvant = (await Dir.GetOk($"/api/negoce/commandes?entite=BBR&clientId={fiche}")).AsArray().Select(c => c!.Id()).ToHashSet();

        // Projet APT de dalles alvéolées : zone, devis à prix libre validé, étapes simples, fabrication par le lot de BECOMAR.
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT", activite: "dalles_alveolees", type: "dallage")).Id();
        var zone = await Prep.DalleAsync(projet, surface, "Plancher haut");
        await Prep.DevisValideAsync(projet, prixLibre: 500);
        await Prep.FaireEtapesSimplesAsync(projet);
        await Dir.PutOk($"/api/projets/{projet}/suivi-activite/zones/{zone}/besoins", new { articleId = article, quantite = surface });
        var lot = (await Dir.GetOk($"/api/projets/{projet}/suivi-activite/lots-disponibles")).AsArray().First(l => l!["articleId"]!.GetValue<Guid>() == article)!.Id();
        await Dir.PostOk($"/api/projets/{projet}/suivi-activite/zones/{zone}/lots", new { lotId = lot, quantite = surface });

        var bl = await Prep.BonLivraisonAsync(projet, [zone]);
        Assert.Equal("APT", bl.Texte("entite"));

        // Le stock de BECOMAR baisse ; celui d'AFRICA PT reçoit puis livre : inchangé.
        Assert.Equal(100m - surface, await Prep.StockAsync("BBR", article));
        Assert.Equal(0m, await Prep.StockAsync("APT", article));

        // Commande de cession de BECOMAR à la fiche AFRICA PT, au prix de vente BECOMAR, et achat né chez AFRICA PT.
        var cession = (await Dir.GetOk($"/api/negoce/commandes?entite=BBR&clientId={fiche}")).AsArray().Single(c => !commandesAvant.Contains(c!.Id()))!;
        Assert.Equal(prixBbr * surface, cession.Nombre("totalHt"));
        var achats = (await Dir.GetOk("/api/negoce/achats?entite=APT")).AsArray();
        Assert.Contains(achats, a => a!["cessionCommandeNumero"]?.GetValue<string>() == cession.Texte("numero"));
    }
}
