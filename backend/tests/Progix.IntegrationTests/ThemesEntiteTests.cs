using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Couleur d'une société (décidé le 2026-12-14) : choisie parmi les modèles proposés, dans la fiche de la société.</summary>
public class ThemesEntiteTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Les_modeles_et_la_couleur_de_chaque_societe_se_lisent()
    {
        var vue = await Dir.GetOk("/api/entites/themes");
        Assert.Equal(6, vue["modeles"]!.AsArray().Count);
        var entites = vue["entites"]!.AsArray();
        Assert.Contains(entites, e => e!.Texte("code") == "APT");
        Assert.Contains(entites, e => e!.Texte("code") == "BBR");
        Assert.All(entites, e => Assert.Contains(vue["modeles"]!.AsArray(), m => m!.Texte("code") == e!.Texte("theme")));
        // BECOMAR part en Graphite (migration BecomarGraphite, 2026-12-14) ; les autres tests remettent sa couleur d'avant.
        Assert.Equal("graphite", entites.First(e => e!.Texte("code") == "BBR")!.Texte("theme"));
    }

    [FactIntegration]
    public async Task La_couleur_se_choisit_parmi_les_modeles_et_un_code_inconnu_est_refuse()
    {
        var fiche = (await Dir.GetOk("/api/parametres/entites"))["entites"]!.AsArray().First(e => e!.Texte("code") == "BBR")!;
        var avant = fiche.Texte("theme");
        JsonObject Corps(string theme)
        {
            var c = fiche.DeepClone().AsObject();
            c["theme"] = theme;
            return c;
        }

        var refus = await Dir.PutAsync("/api/parametres/entites/BBR", Corps("rouge"));
        await Session.Verifier(refus, HttpStatusCode.Conflict, "modèle inconnu");
        Assert.Contains("n'existe pas", await Session.Message(refus));

        try
        {
            Assert.Equal("indigo", (await Dir.PutOk("/api/parametres/entites/BBR", Corps("indigo"))).Texte("theme"));
            var themes = await Dir.GetOk("/api/entites/themes");
            Assert.Equal("indigo", themes["entites"]!.AsArray().First(e => e!.Texte("code") == "BBR")!.Texte("theme"));
        }
        finally
        {
            await Dir.PutOk("/api/parametres/entites/BBR", Corps(avant));
        }
    }
}
