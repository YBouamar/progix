using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// En-tête d'un état de synthèse (décidé le 2026-12-17) : même barre fine et même pied de page que les documents émis ; identité de la société
/// filtrée (logo, raison sociale) ou de PROGIX quand l'état porte sur les deux sociétés ; à droite « SYNTHÈSE » et la date d'édition.
/// </summary>
internal sealed partial class Charte
{
    internal static Charte Etat(ParametresEntite? e, ThemeEntite theme, string titre, bool paysage, string pied)
    {
        var (doc, s) = Nouveau(titre, e?.RaisonSociale ?? "PROGIX");
        var c = new Charte(doc, s, theme);
        var largeurPage = paysage ? 29.7 : 21;
        var utile = largeurPage - 3.0;
        if (paysage) { s.PageSetup.PageWidth = "29.7cm"; s.PageSetup.PageHeight = "21cm"; }
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = "1.5cm";
        s.PageSetup.HeaderDistance = "0.9cm"; s.PageSetup.TopMargin = "3.1cm";
        s.PageSetup.BottomMargin = "1.9cm"; s.PageSetup.FooterDistance = "0.8cm";

        var h = s.Headers.Primary;
        c.Fond(h, largeurPage, 0.22, c.Fonce);
        var t = h.AddTable();
        t.Borders.Visible = false; t.LeftPadding = 0; t.RightPadding = 0;
        const double droite = 7.0;
        double logo = e?.Logo is null ? 0 : 2.2;
        if (logo > 0) t.AddColumn(Cm(logo));
        t.AddColumn(Cm(utile - droite - logo));
        t.AddColumn(Cm(droite));
        var r = t.AddRow(); r.VerticalAlignment = VerticalAlignment.Center;
        var i = 0;
        if (e?.Logo is { } octets)
        {
            var p = r.Cells[i++].AddParagraph();
            var img = p.AddImage("base64:" + Convert.ToBase64String(octets));
            img.LockAspectRatio = true;
            var (lw, lh) = TailleImage(octets);
            if (lw / lh > 1.9 / 1.5) img.Width = "1.9cm"; else img.Height = "1.5cm";
        }
        var id = r.Cells[i++];
        var nom = id.AddParagraph(e?.RaisonSociale ?? "PROGIX"); nom.Format.Font.Size = 15; nom.Format.Font.Bold = true; nom.Format.Font.Color = c.Fonce;
        var sous = id.AddParagraph(e is null ? "Africa PT / MK4 et BECOMAR" : string.Join(" · ", new[] { e.Ville, e.Telephone is null ? null : $"Tél. {e.Telephone}", e.Email }.Where(x => x is not null)));
        sous.Format.Font.Size = 8.5; sous.Format.Font.Color = Gris;

        var d = r.Cells[i];
        var pt = d.AddParagraph(Espace("SYNTHÈSE")); pt.Format.Alignment = ParagraphAlignment.Right;
        pt.Format.Font.Name = Polices.Fine; pt.Format.Font.Size = 18; pt.Format.Font.Color = c.Fonce;
        var date = $"Édité le {DocumentsPdf.Maroc(DateTime.UtcNow):dd/MM/yyyy 'à' HH:mm}";
        var pp = d.AddParagraph(date); pp.Format.Alignment = ParagraphAlignment.Right; pp.Format.Font.Name = Polices.DemiGras; pp.Format.Font.Size = 8.5;
        pp.Format.Font.Color = c.Fonce; pp.Format.SpaceBefore = 5;

        c.Pied(pied, utile);
        return c;
    }
}

/// <summary>Mise en page d'un état de synthèse : titre, filtres, indicateurs en cartes, puis chaque tableau avec sa ligne de total.</summary>
public static class EtatsPdf
{
    public static byte[] Generer(EtatPdf etat, ParametresEntite? e)
    {
        var theme = e is null ? ThemesEntite.Modeles.First(m => m.Code == "graphite") : Charte.Theme(e);
        var utile = etat.Paysage ? 26.7 : 18.0;
        var c = Charte.Etat(e, theme, etat.Titre, etat.Paysage, $"PROGIX · état de synthèse, document interne, édité par {etat.EditePar}");
        var s = c.S;

        var titre = s.AddParagraph(etat.Titre); titre.Format.Font.Size = 16; titre.Format.Font.Name = Polices.DemiGras; titre.Format.Font.Color = c.Fonce;
        var filtres = s.AddParagraph(etat.Filtres.Count == 0 ? "Aucun filtre" : string.Join(" · ", etat.Filtres));
        filtres.Format.Font.Color = Charte.Gris; filtres.Format.SpaceAfter = "0.35cm";

        if (etat.Indicateurs.Count > 0)
        {
            var parLigne = etat.Paysage ? 6 : 4;
            var k = s.AddTable(); k.Borders.Visible = false; k.LeftPadding = 7; k.RightPadding = 7; k.Rows.LeftIndent = 0;
            for (var x = 0; x < parLigne; x++) k.AddColumn(Charte.Cm(Math.Round(utile / parLigne, 2)));
            foreach (var bloc in etat.Indicateurs.Chunk(parLigne))
            {
                var kr = k.AddRow(); kr.TopPadding = 6; kr.BottomPadding = 6;
                for (var x = 0; x < bloc.Length; x++)
                {
                    var b = kr.Cells[x].Borders;
                    b.Left.Width = 1.5; b.Left.Color = c.Fonce;
                    kr.Cells[x].Shading.Color = c.Clair;
                    var l = kr.Cells[x].AddParagraph(bloc[x].Key); l.Format.Font.Size = 8; l.Format.Font.Color = Charte.GrisDoux;
                    var v = kr.Cells[x].AddParagraph(bloc[x].Value); v.Format.Font.Size = 11; v.Format.Font.Bold = true; v.Format.SpaceBefore = 1; v.Format.Font.Color = c.Fonce;
                }
                k.AddRow().Height = "0.15cm";
            }
            s.AddParagraph().Format.SpaceAfter = "0.2cm";
        }

        foreach (var section in etat.Sections)
        {
            if (section.Titre is not null) c.Rubrique(section.Titre, "0.3cm");
            var total = section.Colonnes.Sum(x => x.Largeur);
            var tableau = c.Tableau(section.Colonnes.Select(x => (Math.Round(x.Largeur / total * utile, 2), x.Titre, x.Droite)).ToArray());
            tableau.Format.Font.Size = etat.Paysage ? 8 : 8.5;
            foreach (var l in section.Lignes)
            {
                var ligne = Charte.Ligne(tableau, [.. l]);
                ligne.TopPadding = 3; ligne.BottomPadding = 3;
            }
            if (section.Lignes.Count == 0)
            {
                var r = tableau.AddRow(); r.TopPadding = 5; r.BottomPadding = 5;
                r.Cells[0].MergeRight = section.Colonnes.Count - 1;
                r.Cells[0].AddParagraph(section.Vide).Format.Font.Color = Charte.GrisDoux;
            }
            else if (section.Total is { } t)
            {
                var r = tableau.AddRow(); r.TopPadding = 5; r.BottomPadding = 5; r.Shading.Color = c.Clair;
                for (var x = 0; x < t.Count && x < section.Colonnes.Count; x++)
                {
                    var p = r.Cells[x].AddParagraph(t[x]); p.Format.Font.Name = Polices.DemiGras; p.Format.Font.Color = c.Fonce;
                }
            }
            s.AddParagraph().Format.SpaceAfter = "0.2cm";
        }
        return c.Rendu();
    }
}
