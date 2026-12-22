using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Endpoints;

namespace Progix.Tests.Devis;

/// <summary>Import Excel d'un devis : la surface du fichier est reprise comme une saisie dans la grille (dalles créées par niveaux, surface à 0).</summary>
public class ImportSurfaceTests
{
    private const string Reference = "BBR-2026-00012-22A";

    /// <summary>Trame du devis, colonne Surface remplie avec cette valeur, relue par l'import.</summary>
    private static JsonElement Importer(decimal surfaceDalle, XLCellValue saisie)
    {
        var d = new DevisEntete
        {
            Numero = "DEV-00007-2026", Version = 1,
            Lignes = [new LigneDevis { Reference = Reference, Emplacement = "RADIER", Surface = surfaceDalle, RatioActif = 4.6m }],
        };
        var octets = DevisImportEndpoints.TrameCalcul(d, null, null, []);
        using var wb = new XLWorkbook(new MemoryStream(octets));
        wb.Worksheet("Dalles").Cell(2, 3).Value = saisie;
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        var r = DevisImportEndpoints.Analyser(new FormFile(ms, 0, ms.Length, "fichier", "trame.xlsx"), d.Lignes);
        var valeur = Assert.IsAssignableFrom<IValueHttpResult>(r).Value;
        return JsonSerializer.SerializeToElement(valeur).GetProperty("lignes")[0];
    }

    [Fact]
    public void Dalle_sans_surface_la_surface_du_fichier_est_reprise()
    {
        var l = Importer(0, 412.5);
        Assert.True(l.GetProperty("valide").GetBoolean(), l.GetProperty("message").GetString());
        Assert.Equal(412.5m, l.GetProperty("surface").GetDecimal());
        Assert.Equal(0m, l.GetProperty("surfaceDalle").GetDecimal());
        Assert.True(l.GetProperty("surfaceModifiee").GetBoolean());
    }

    [Fact]
    public void Surface_differente_reprise_et_signalee_saisie_en_texte_arrondie()
    {
        var l = Importer(300, "320,456");
        Assert.True(l.GetProperty("valide").GetBoolean());
        Assert.Equal(320.46m, l.GetProperty("surface").GetDecimal());
        Assert.True(l.GetProperty("surfaceModifiee").GetBoolean());
    }

    [Fact]
    public void Surface_vide_nulle_ou_identique_celle_de_la_dalle_est_gardee()
    {
        foreach (var saisie in new XLCellValue[] { Blank.Value, 0, 300 })
        {
            var l = Importer(300, saisie);
            Assert.True(l.GetProperty("valide").GetBoolean());
            Assert.Equal(300m, l.GetProperty("surface").GetDecimal());
            Assert.False(l.GetProperty("surfaceModifiee").GetBoolean());
        }
    }

    [Fact]
    public void Surface_negative_illisible_ou_demesuree_refusee()
    {
        foreach (var saisie in new XLCellValue[] { -5, "abc", 1_000_001 })
        {
            var l = Importer(300, saisie);
            Assert.False(l.GetProperty("valide").GetBoolean());
            Assert.Contains("Surface", l.GetProperty("message").GetString());
        }
    }

    /// <summary>Import d'une trame d'une dalle, avec une deuxième ligne sans référence remplie par le test.</summary>
    private static JsonElement ImporterAvecLigneEnPlus(Action<IXLRow> remplir)
    {
        var d = new DevisEntete { Numero = "DEV-00007-2026", Version = 1, Lignes = [new LigneDevis { Reference = Reference, Surface = 580, RatioActif = 4.6m }] };
        using var wb = new XLWorkbook(new MemoryStream(DevisImportEndpoints.TrameCalcul(d, null, null, [])));
        remplir(wb.Worksheet("Dalles").Row(3));
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        var r = DevisImportEndpoints.Analyser(new FormFile(ms, 0, ms.Length, "fichier", "trame.xlsx"), d.Lignes);
        return JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(r).Value).GetProperty("lignes");
    }

    [Fact]
    public void Ligne_sans_reference_vide_a_zero_ou_avec_formules_seules_ignoree()
    {
        Assert.Equal(1, ImporterAvecLigneEnPlus(r => r.Cell(14).Value = 0).GetArrayLength());
        Assert.Equal(1, ImporterAvecLigneEnPlus(r => { r.Cell(3).Value = "0"; r.Cell(22).Value = 85; r.Cell(23).FormulaA1 = "ROUND(V3*C3,2)"; }).GetArrayLength());
    }

    [Fact]
    public void Ligne_sans_reference_avec_une_valeur_reste_signalee()
    {
        var lignes = ImporterAvecLigneEnPlus(r => r.Cell(3).Value = 120);
        Assert.Equal(2, lignes.GetArrayLength());
        Assert.Contains("Référence manquante", lignes[1].GetProperty("message").GetString());
    }
}
