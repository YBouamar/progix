using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// États de synthèse imprimés comme ceux de l'ancien logiciel de l'entreprise (« Centre d'infos », décidé le 2026-12-20) : sobres, en noir et blanc,
/// denses. En tête de chaque page : titre en gras majuscules à gauche, « Edition le : JJ/MM/AAAA » au centre, « Page : n / N » à droite, filet fin.
/// Sous le titre, le rappel des critères de l'état (« Client : », « Date du : Au : »...). Puis le tableau quadrillé, en-têtes en gras centrés,
/// montants alignés à droite au format français, sous-totaux en gras et ligne de total en pied. Pas d'en-tête de société : les exemples n'en ont pas.
/// A4 paysage pour les états larges.
/// </summary>
public static class EtatsPdf
{
    private static readonly Color Noir = new(0x00, 0x00, 0x00);
    private static readonly Color Gris = new(0x55, 0x55, 0x55);
    private static readonly Color FilGris = new(0xB0, 0xB0, 0xB0);
    private static readonly Color FondSousTotal = new(0xEE, 0xEE, 0xEE);

    private static string Cm(double v) => $"{v.ToString(CultureInfo.InvariantCulture)}cm";

    public static byte[] Generer(EtatPdf etat)
    {
        Polices.Installer();
        var doc = new Document { Info = { Title = etat.Titre, Author = "PROGIX" } };
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Polices.Famille; normal.Font.Size = 7; normal.Font.Color = Noir;

        var s = doc.AddSection();
        s.PageSetup = doc.DefaultPageSetup.Clone();
        s.PageSetup.PageFormat = PageFormat.A4;
        // Paysage : dimensions données explicitement, la copie des réglages par défaut fige le format portrait.
        if (etat.Paysage) { s.PageSetup.PageWidth = "29.7cm"; s.PageSetup.PageHeight = "21cm"; }
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = "1.4cm";
        s.PageSetup.TopMargin = "2.1cm"; s.PageSetup.HeaderDistance = "1cm";
        s.PageSetup.BottomMargin = "1.4cm"; s.PageSetup.FooterDistance = "0.7cm";
        var utile = (etat.Paysage ? 29.7 : 21.0) - 2.8;

        // En-tête de chaque page : titre, date d'édition, pagination, filet fin dessous.
        var h = s.Headers.Primary.AddTable();
        h.Borders.Visible = false; h.LeftPadding = 0; h.RightPadding = 0;
        h.AddColumn(Cm(utile * 0.45)); h.AddColumn(Cm(utile * 0.30)); h.AddColumn(Cm(utile * 0.25));
        var r = h.AddRow(); r.VerticalAlignment = VerticalAlignment.Bottom; r.BottomPadding = 2;
        r.Borders.Bottom.Width = 0.6; r.Borders.Bottom.Color = FilGris;
        var t = r.Cells[0].AddParagraph(etat.Titre.ToUpper(CultureInfo.GetCultureInfo("fr-FR")));
        t.Format.Font.Size = 12; t.Format.Font.Bold = true;
        var le = r.Cells[1].AddParagraph($"Edition le : {DateTime.UtcNow.AddHours(1):dd/MM/yyyy}");
        le.Format.Alignment = ParagraphAlignment.Center; le.Format.Font.Bold = true; le.Format.Font.Size = 7.5;
        var page = r.Cells[2].AddParagraph();
        page.Format.Alignment = ParagraphAlignment.Right; page.Format.Font.Bold = true; page.Format.Font.Size = 7.5;
        page.AddText("Page : "); page.AddPageField(); page.AddText(" / "); page.AddNumPagesField();

        // Rappel des critères de l'état (comme les exemples : un critère par ligne, en gras, même vide).
        var premier = true;
        foreach (var f in etat.Filtres)
        {
            var p = s.AddParagraph(f);
            p.Format.Font.Bold = true; p.Format.Font.Size = 7; p.Format.SpaceAfter = "0.12cm";
            if (premier) { p.Format.SpaceBefore = "0.1cm"; premier = false; }
        }

        // Indicateurs (autres états seulement) : une grille simple libellé / valeur.
        if (etat.Indicateurs.Count > 0)
        {
            s.AddParagraph().Format.SpaceAfter = "0.1cm";
            const int parLigne = 4;
            var k = s.AddTable();
            k.Borders.Width = 0.5; k.Borders.Color = Noir; k.LeftPadding = 3; k.RightPadding = 3;
            for (var x = 0; x < parLigne; x++) { k.AddColumn(Cm(utile / parLigne * 0.6)); k.AddColumn(Cm(utile / parLigne * 0.4)).Format.Alignment = ParagraphAlignment.Right; }
            foreach (var bloc in etat.Indicateurs.Chunk(parLigne))
            {
                var kr = k.AddRow(); kr.TopPadding = 2; kr.BottomPadding = 2;
                for (var x = 0; x < bloc.Length; x++)
                {
                    kr.Cells[2 * x].AddParagraph(bloc[x].Key);
                    kr.Cells[2 * x + 1].AddParagraph(bloc[x].Value).Format.Font.Bold = true;
                }
            }
        }
        s.AddParagraph().Format.SpaceAfter = "0.2cm";

        foreach (var section in etat.Sections)
        {
            if (section.Titre is not null)
            {
                var rt = s.AddParagraph(section.Titre.ToUpper(CultureInfo.GetCultureInfo("fr-FR")));
                rt.Format.Font.Bold = true; rt.Format.Font.Size = 8; rt.Format.SpaceBefore = "0.25cm"; rt.Format.SpaceAfter = "0.1cm";
                rt.Format.KeepWithNext = true;
            }
            var total = section.Colonnes.Sum(c => c.Largeur);
            var tab = s.AddTable();
            tab.Borders.Width = 0.5; tab.Borders.Color = Noir; tab.LeftPadding = 2.5; tab.RightPadding = 2.5;
            tab.Format.Font.Size = 6.8;
            foreach (var c in section.Colonnes)
                tab.AddColumn(Cm(Math.Round(c.Largeur / total * utile, 2))).Format.Alignment =
                    c.Droite ? ParagraphAlignment.Right : c.Centre ? ParagraphAlignment.Center : ParagraphAlignment.Left;
            var en = tab.AddRow(); en.HeadingFormat = true; en.TopPadding = 3; en.BottomPadding = 3; en.VerticalAlignment = VerticalAlignment.Center;
            for (var x = 0; x < section.Colonnes.Count; x++)
            {
                var p = en.Cells[x].AddParagraph(section.Colonnes[x].Titre);
                p.Format.Font.Bold = true; p.Format.Alignment = ParagraphAlignment.Center;
            }
            for (var n = 0; n < section.Lignes.Count; n++)
            {
                var ligne = section.Lignes[n];
                var lr = tab.AddRow(); lr.TopPadding = 1.8; lr.BottomPadding = 1.8; lr.VerticalAlignment = VerticalAlignment.Center;
                var sousTotal = section.SousTotaux?.Contains(n) == true;
                if (sousTotal) lr.Shading.Color = FondSousTotal;
                var debut = sousTotal ? Fusionner(lr, ligne) : 0;
                for (var x = 0; x < ligne.Count && x < section.Colonnes.Count; x++)
                {
                    if (x > 0 && x <= debut) continue;
                    var p = lr.Cells[x].AddParagraph(ligne[x]);
                    if (sousTotal) p.Format.Font.Bold = true;
                }
            }
            if (section.Lignes.Count == 0)
            {
                var vr = tab.AddRow(); vr.TopPadding = 4; vr.BottomPadding = 4;
                vr.Cells[0].MergeRight = section.Colonnes.Count - 1;
                var p = vr.Cells[0].AddParagraph(section.Vide); p.Format.Font.Color = Gris; p.Format.Font.Italic = true; p.Format.Alignment = ParagraphAlignment.Center;
            }
            else if (section.Total is { } tot)
            {
                var tr = tab.AddRow(); tr.TopPadding = 3; tr.BottomPadding = 3; tr.Borders.Top.Width = 1.2;
                var fin = Fusionner(tr, tot);
                for (var x = 0; x < tot.Count && x < section.Colonnes.Count; x++)
                {
                    if (x > 0 && x <= fin) continue;
                    var p = tr.Cells[x].AddParagraph(tot[x]); p.Format.Font.Bold = true;
                }
            }
            s.AddParagraph().Format.SpaceAfter = "0.15cm";
        }
        var rendu = new PdfDocumentRenderer { Document = doc };
        rendu.RenderDocument();
        using var ms = new MemoryStream();
        rendu.PdfDocument.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Ligne de total ou de sous-total : son libellé (première cellule) s'étend sur les cellules vides qui le suivent, pour ne pas se replier.
    /// Rend le rang de la dernière cellule fusionnée (0 sans fusion).
    /// </summary>
    private static int Fusionner(Row r, IReadOnlyList<string> cellules)
    {
        var n = 0;
        while (n + 1 < cellules.Count && string.IsNullOrEmpty(cellules[n + 1])) n++;
        if (n > 0) r.Cells[0].MergeRight = n;
        return n;
    }
}
