using System.Net;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>
/// Reprise de l'ancien stock de la logistique (décidée le 2026-12-12) : unique, au coût unitaire obligatoire par article, tout ou rien.
/// Mise en place simplifiée : l'ancien stock s'insère en base (aucun écran ne le saisit plus), sans commande envoyée à rattacher.
/// </summary>
public class RepriseStockTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task La_reprise_exige_un_cout_puis_se_fait_une_seule_fois()
    {
        await Bd.InsererAncienStockAsync("BBR", "ancrage:4", 120);

        var apercu = await Dir.GetOk("/api/logistique/reprise-stock");
        Assert.False(apercu["faite"]!.GetValue<bool>());
        Assert.True(apercu["aReprendre"]!.GetValue<bool>());
        var ligne = apercu["entites"]!.AsArray().Single(e => e!.Texte("entite") == "BBR")!["lignes"]!.AsArray().Single(l => l!.Texte("code") == "ancrage:4")!;
        Assert.Equal(120m, ligne.Nombre("restant"));

        // Sans coût pour l'article : refus nommant l'article, rien n'est repris.
        var sansCout = await Dir.PostAsync("/api/logistique/reprise-stock", new { couts = new Dictionary<string, decimal>() });
        await Session.Verifier(sansCout, HttpStatusCode.Conflict, "reprise sans coût");
        Assert.StartsWith("Saisissez le coût unitaire de", await Session.Message(sansCout));
        Assert.False((await Dir.GetOk("/api/logistique/reprise-stock"))["faite"]!.GetValue<bool>());

        // Avec le coût : succès, le stock unique reçoit l'inventaire de départ.
        await Session.Verifier(await Dir.PostAsync("/api/logistique/reprise-stock", new { couts = new Dictionary<string, decimal> { ["ancrage:4"] = 55m } }),
            HttpStatusCode.NoContent, "reprise au coût saisi");
        Assert.True((await Dir.GetOk("/api/logistique/reprise-stock"))["faite"]!.GetValue<bool>());
        var stock = (await Dir.GetOk("/api/logistique/stock?entite=BBR"))["articles"]!.AsArray().Single(a => a!.Texte("code") == "ancrage:4")!;
        Assert.Equal(120m, stock.Nombre("restant"));

        // Seconde reprise : refusée.
        var seconde = await Dir.PostAsync("/api/logistique/reprise-stock", new { couts = new Dictionary<string, decimal> { ["ancrage:4"] = 55m } });
        await Session.Verifier(seconde, HttpStatusCode.Conflict, "seconde reprise");
        Assert.Contains("déjà été repris", await Session.Message(seconde));
        Assert.Equal(120m, (await Dir.GetOk("/api/logistique/stock?entite=BBR"))["articles"]!.AsArray().Single(a => a!.Texte("code") == "ancrage:4")!.Nombre("restant"));
    }
}
