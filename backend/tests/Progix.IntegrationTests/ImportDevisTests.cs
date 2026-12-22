using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Trame Excel d'un devis remplie avec les surfaces de dalles créées sans surface : import, enregistrement, surface portée sur la dalle.</summary>
public class ImportDevisTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Surface_du_fichier_importee_puis_enregistree_sur_la_dalle()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "BBR")).Id();
        await Dir.PostOk($"/api/projets/{pid}/dalles", new { bloc = "A", immeuble = (string?)null, niveau = 1, detail = (string?)null, surface = 0 });
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        var url = $"/api/devis/{devis.Id()}";
        Assert.Equal(0m, devis["lignes"]![0]!.Nombre("surface"));

        using var wb = new XLWorkbook(new MemoryStream(await Dir.Client.GetByteArrayAsync($"{url}/import/modele")));
        wb.Worksheet("Dalles").Cell(2, 3).Value = 412.5;
        wb.Worksheet("Dalles").Cell(2, 4).Value = 4.6;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        var fichier = new ByteArrayContent(ms.ToArray());
        fichier.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var corps = new MultipartFormDataContent { { fichier, "fichier", "trame.xlsx" } };
        var r = await Dir.Client.PostAsync($"{url}/import", corps);
        var texte = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, texte);
        var lue = JsonNode.Parse(texte)!["lignes"]![0]!;
        Assert.True(lue["valide"]!.GetValue<bool>(), texte);

        // L'écran reporte la ligne dans la grille puis enregistre le brouillon.
        var apres = await Dir.PutOk(url, new
        {
            dateDevis = devis.Texte("dateDevis"), dureeValidite = 30, remiseM2 = 0,
            lignes = new[] { new { id = lue.Id(), surface = lue.Nombre("surface"), ratioActif = lue.Nombre("ratioActif"), ratioPassif = 0, systemes = Array.Empty<object>() } },
        });
        Assert.Equal(412.5m, apres["lignes"]![0]!.Nombre("surface"));
        Assert.Equal(412.5m, apres.Nombre("surfaceTotale"));
        Assert.True(apres.Nombre("totalHT") > 0);
        var relu = await Dir.GetOk(url);
        Assert.Equal(412.5m, relu["lignes"]![0]!.Nombre("surface"));
    }
}
