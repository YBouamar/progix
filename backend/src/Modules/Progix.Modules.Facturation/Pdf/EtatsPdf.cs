using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// États de synthèse (décidés le 2026-12-17) dans la charte des documents : en-tête de la société filtrée (logo, raison sociale, coordonnées,
/// filet marine) ou de PROGIX quand l'état porte sur les deux sociétés ; à droite « SYNTHÈSE » et la date d'édition ; indicateurs en cartes,
/// tableaux à en-tête marine avec leur ligne de total ; pied de page « document interne » et pagination. A4 paysage pour les états larges.
/// </summary>
public static class EtatsPdf
{
    private static readonly Color Marine = DocumentsPdf.Marine;
    private static readonly Color Gris = DocumentsPdf.Gris;
    private static readonly Color Trait = new(0xCF, 0xD4, 0xE2);
    private static readonly Color Fond = new(0xF4, 0xF5, 0xF9);
    private static readonly Color Blanc = new(0xFF, 0xFF, 0xFF);

    private static string Cm(double v) => $"{v.ToString(CultureInfo.InvariantCulture)}cm";

    public static byte[] Generer(EtatPdf etat, ParametresEntite? e)
    {
        Polices.Installer();
        var doc = new Document { Info = { Title = etat.Titre, Author = e?.RaisonSociale ?? "PROGIX" } };
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Polices.Famille; normal.Font.Size = 8.5; normal.Font.Color = new Color(0x1A, 0x1D, 0x2E);

        var s = doc.AddSection();
        s.PageSetup = doc.DefaultPageSetup.Clone();
        s.PageSetup.PageFormat = PageFormat.A4;
        // Paysage : dimensions données explicitement, la copie des réglages par défaut fige le format portrait.
        if (etat.Paysage) { s.PageSetup.PageWidth = "29.7cm"; s.PageSetup.PageHeight = "21cm"; }
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = "1.5cm";
        s.PageSetup.TopMargin = "3.6cm"; s.PageSetup.HeaderDistance = "1cm";
        s.PageSetup.BottomMargin = "1.9cm"; s.PageSetup.FooterDistance = "0.8cm";
        var utile = (etat.Paysage ? 29.7 : 21.0) - 3.0;

        // En-tête : identité à gauche, « SYNTHÈSE » et date à droite, filet marine dessous.
        var h = s.Headers.Primary.AddTable();
        h.Borders.Visible = false; h.LeftPadding = 0; h.RightPadding = 0;
        const double droite = 6.5;
        var logo = e?.Logo is null ? 0 : 2.6;
        if (logo > 0) h.AddColumn(Cm(logo));
        h.AddColumn(Cm(utile - droite - logo)); h.AddColumn(Cm(droite));
        var r = h.AddRow(); r.VerticalAlignment = VerticalAlignment.Center; r.Height = "1.7cm";
        var i = 0;
        if (e?.Logo is { } octets)
        {
            var img = r.Cells[i++].AddImage("base64:" + Convert.ToBase64String(octets));
            img.LockAspectRatio = true; img.Height = "1.5cm";
        }
        var id = r.Cells[i++];
        var nom = id.AddParagraph(e?.RaisonSociale ?? "PROGIX"); nom.Format.Font.Size = 15; nom.Format.Font.Bold = true; nom.Format.Font.Color = Marine;
        var sous = id.AddParagraph(e is null ? "Africa PT / MK4 et BECOMAR"
            : string.Join(" · ", new[] { e.Ville, e.Telephone is null ? null : $"Tél. {e.Telephone}", e.Email }.Where(x => x is not null)));
        sous.Format.Font.Color = Gris;
        var d = r.Cells[i];
        var t = d.AddParagraph("SYNTHÈSE"); t.Format.Alignment = ParagraphAlignment.Right; t.Format.Font.Size = 16; t.Format.Font.Bold = true; t.Format.Font.Color = Marine;
        var le = d.AddParagraph($"Édité le {DateTime.UtcNow.AddHours(1):dd/MM/yyyy 'à' HH:mm}"); le.Format.Alignment = ParagraphAlignment.Right; le.Format.Font.Color = Gris;
        var filet = s.Headers.Primary.AddParagraph();
        filet.Format.SpaceBefore = "0.2cm"; filet.Format.Borders.Top.Width = 1.2; filet.Format.Borders.Top.Color = Marine;

        var pied = s.Footers.Primary.AddParagraph();
        pied.Format.Font.Size = 7; pied.Format.Font.Color = Gris; pied.Format.Borders.Top.Width = 0.5; pied.Format.Borders.Top.Color = Trait; pied.Format.Borders.DistanceFromTop = "0.15cm";
        pied.Format.TabStops.AddTabStop(Cm(utile), TabAlignment.Right);
        pied.AddText($"PROGIX · état de synthèse, document interne, édité par {etat.EditePar}");
        pied.AddTab(); pied.AddText("Page "); pied.AddPageField(); pied.AddText(" sur "); pied.AddNumPagesField();

        // Titre et filtres appliqués.
        var titre = s.AddParagraph(etat.Titre); titre.Format.Font.Size = 14; titre.Format.Font.Bold = true; titre.Format.Font.Color = Marine;
        var filtres = s.AddParagraph(etat.Filtres.Count == 0 ? "Aucun filtre" : string.Join(" · ", etat.Filtres));
        filtres.Format.Font.Color = Gris; filtres.Format.SpaceAfter = "0.35cm";

        if (etat.Indicateurs.Count > 0)
        {
            var parLigne = etat.Paysage ? 6 : 4;
            var k = s.AddTable(); k.Borders.Visible = false; k.LeftPadding = 6; k.RightPadding = 6;
            for (var x = 0; x < parLigne; x++) k.AddColumn(Cm(Math.Round(utile / parLigne, 2)));
            foreach (var bloc in etat.Indicateurs.Chunk(parLigne))
            {
                var kr = k.AddRow(); kr.TopPadding = 5; kr.BottomPadding = 5;
                for (var x = 0; x < bloc.Length; x++)
                {
                    var c = kr.Cells[x];
                    c.Shading.Color = Fond; c.Borders.Left.Width = 1.5; c.Borders.Left.Color = Marine;
                    var l = c.AddParagraph(bloc[x].Key); l.Format.Font.Size = 7.5; l.Format.Font.Color = Gris;
                    var v = c.AddParagraph(bloc[x].Value); v.Format.Font.Size = 10.5; v.Format.Font.Bold = true; v.Format.Font.Color = Marine; v.Format.SpaceBefore = 1;
                }
                k.AddRow().Height = "0.15cm";
            }
            s.AddParagraph().Format.SpaceAfter = "0.15cm";
        }

        foreach (var section in etat.Sections)
        {
            if (section.Titre is not null)
            {
                var rt = s.AddParagraph(section.Titre.ToUpper(CultureInfo.GetCultureInfo("fr-FR")));
                rt.Format.Font.Bold = true; rt.Format.Font.Size = 9; rt.Format.Font.Color = Marine; rt.Format.SpaceBefore = "0.3cm"; rt.Format.SpaceAfter = "0.12cm";
                rt.Format.KeepWithNext = true;
            }
            var total = section.Colonnes.Sum(c => c.Largeur);
            var tab = s.AddTable();
            tab.Borders.Visible = false; tab.LeftPadding = 3; tab.RightPadding = 3;
            tab.Format.Font.Size = etat.Paysage ? 7.5 : 8;
            foreach (var c in section.Colonnes)
                tab.AddColumn(Cm(Math.Round(c.Largeur / total * utile, 2))).Format.Alignment = c.Droite ? ParagraphAlignment.Right : ParagraphAlignment.Left;
            var en = tab.AddRow(); en.HeadingFormat = true; en.Shading.Color = Marine; en.TopPadding = 3.5; en.BottomPadding = 3.5;
            for (var x = 0; x < section.Colonnes.Count; x++)
            {
                var p = en.Cells[x].AddParagraph(section.Colonnes[x].Titre); p.Format.Font.Color = Blanc; p.Format.Font.Bold = true; p.Format.Font.Size = 7;
            }
            foreach (var ligne in section.Lignes)
            {
                var lr = tab.AddRow(); lr.TopPadding = 2.5; lr.BottomPadding = 2.5; lr.Borders.Bottom.Width = 0.5; lr.Borders.Bottom.Color = Trait;
                for (var x = 0; x < ligne.Count && x < section.Colonnes.Count; x++) lr.Cells[x].AddParagraph(ligne[x]);
            }
            if (section.Lignes.Count == 0)
            {
                var vr = tab.AddRow(); vr.TopPadding = 5; vr.BottomPadding = 5;
                vr.Cells[0].MergeRight = section.Colonnes.Count - 1;
                var p = vr.Cells[0].AddParagraph(section.Vide); p.Format.Font.Color = Gris; p.Format.Font.Italic = true;
            }
            else if (section.Total is { } tot)
            {
                var tr = tab.AddRow(); tr.TopPadding = 4; tr.BottomPadding = 4; tr.Shading.Color = Fond;
                for (var x = 0; x < tot.Count && x < section.Colonnes.Count; x++)
                {
                    var p = tr.Cells[x].AddParagraph(tot[x]); p.Format.Font.Bold = true; p.Format.Font.Color = Marine;
                }
            }
            s.AddParagraph().Format.SpaceAfter = "0.15cm";
        }
        return DocumentsPdf.Rendu(doc);
    }
}
