using System.Globalization;
using System.Text.RegularExpressions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// Charte commune de tous les PDF émis (maquette validée par Yassine le 2026-12-14) : police IBM Plex Sans, couleur foncée et couleur claire
/// du modèle de la société émettrice (<see cref="ThemesEntite"/>), en-tête à barre fine ou à bandeau plein, blocs à trait, tableaux à en-tête clair,
/// totaux à droite, conditions sur fond gris, signature électronique encadrée, pied de page sur une ligne avec la pagination.
/// Seule la présentation vit ici : le contenu et les mentions restent dans chaque générateur.
/// </summary>
internal sealed partial class Charte
{
    internal static readonly Color Texte = Hex("#1c1f26");
    internal static readonly Color Gris = Hex("#4a4f5c");
    /// <summary>Gris des libellés et du pied de page, le plus clair autorisé (contraste suffisant, jamais plus clair que #767676).</summary>
    internal static readonly Color GrisDoux = Hex("#5b6170");
    internal static readonly Color Filet = Hex("#e4e6eb");
    internal static readonly Color FiletFort = Hex("#d6d9e0");
    internal static readonly Color FondGris = Hex("#f6f7f9");
    internal static readonly Color Blanc = Hex("#ffffff");
    internal static readonly Color Rouge = Hex("#a61b1b");

    /// <summary>Largeur utile d'une page A4 portrait : 21 cm moins deux marges de 1,8 cm.</summary>
    internal const double Largeur = 17.4;
    private const double Corps = 9;
    internal const double CorpsTexte = Corps;

    /// <summary>Barre fine en haut de page (facture et documents courants) ou bandeau plein foncé (devis).</summary>
    internal enum StyleEntete { Barre, Bandeau }

    public Document Doc { get; }
    public Section S { get; }
    public Color Fonce { get; }
    public Color Clair { get; }

    private Charte(Document doc, Section s, ThemeEntite theme)
    {
        Doc = doc; S = s; Fonce = Hex(theme.Fonce); Clair = Hex(theme.Clair);
    }

    internal static Color Hex(string h) => new(byte.Parse(h[1..3], NumberStyles.HexNumber), byte.Parse(h[3..5], NumberStyles.HexNumber), byte.Parse(h[5..7], NumberStyles.HexNumber));
    internal static string Cm(double v) => v.ToString(CultureInfo.InvariantCulture) + "cm";

    /// <summary>Modèle de couleur de la société émettrice, tel que choisi dans sa fiche.</summary>
    internal static ThemeEntite Theme(ParametresEntite e) => ThemesEntite.Pour(e.Theme, e.Code);

    private static (Document, Section) Nouveau(string titre, string? auteur)
    {
        Polices.Installer();
        var doc = new Document { Info = { Title = titre, Author = auteur ?? "" } };
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Polices.Famille; normal.Font.Size = Corps; normal.Font.Color = Texte;
        var s = doc.AddSection();
        s.PageSetup = doc.DefaultPageSetup.Clone();
        s.PageSetup.PageFormat = PageFormat.A4;
        return (doc, s);
    }

    /// <summary>
    /// Page A4 d'un document émis : en-tête (logo, raison sociale, coordonnées ; type, numéro et pastille de date) et pied de page
    /// (mentions légales sur une ligne, « Page x / y »). Un titre terminé par « (ANNULÉ) », « (BROUILLON) »... affiche cet état sous le type.
    /// </summary>
    /// <param name="complement">Ligne discrète sous le numéro (ancienne numérotation...), facultative.</param>
    internal static Charte Ouvrir(ParametresEntite e, string type, string numero, string? pastille, StyleEntete style = StyleEntete.Barre, string? complement = null)
    {
        var (doc, s) = Nouveau(numero, e.RaisonSociale);
        var c = new Charte(doc, s, Theme(e));
        var bandeau = style == StyleEntete.Bandeau;
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = "1.8cm";
        s.PageSetup.HeaderDistance = bandeau ? "0.75cm" : "1.05cm";
        s.PageSetup.TopMargin = bandeau ? "4.5cm" : "4.15cm";
        s.PageSetup.BottomMargin = "2.1cm"; s.PageSetup.FooterDistance = "0.8cm";

        var h = s.Headers.Primary;
        c.Fond(h, 21, bandeau ? 3.75 : 0.22, c.Fonce);
        var surFonce = bandeau;
        var couleurNom = surFonce ? Blanc : c.Fonce;
        var couleurCoord = surFonce ? c.Clair : Gris;

        var t = h.AddTable();
        t.Borders.Visible = false; t.LeftPadding = 0; t.RightPadding = 0;
        const double droite = 6.6;
        double logo = e.Logo is null ? 0 : 2.6;
        if (logo > 0) t.AddColumn(Cm(logo));
        t.AddColumn(Cm(Largeur - droite - logo));
        t.AddColumn(Cm(droite));
        var r = t.AddRow(); r.VerticalAlignment = VerticalAlignment.Center;
        var i = 0;
        if (e.Logo is not null)
        {
            // Logo dans un cadre blanc sur le bandeau ; il garde ses proportions dans 2,2 x 2 cm.
            var cl = r.Cells[i++];
            var boite = cl.Elements.AddTable(); boite.Borders.Visible = false; boite.AddColumn("2.3cm");
            var br = boite.AddRow(); br.Height = "2.1cm"; br.VerticalAlignment = VerticalAlignment.Center;
            if (surFonce) br.Shading.Color = Blanc;
            boite.LeftPadding = boite.RightPadding = surFonce ? 3 : 0;
            var p = br.Cells[0].AddParagraph(); p.Format.Alignment = ParagraphAlignment.Center;
            var img = p.AddImage("base64:" + Convert.ToBase64String(e.Logo));
            img.LockAspectRatio = true;
            var (lw, lh) = TailleImage(e.Logo);
            if (lw / lh > 2.1 / 1.9) img.Width = surFonce ? "2.1cm" : "2.2cm"; else img.Height = "1.9cm";
        }
        var id = r.Cells[i++];
        var nom = id.AddParagraph(e.RaisonSociale); nom.Format.Font.Size = 16; nom.Format.Font.Bold = true; nom.Format.Font.Color = couleurNom; nom.Format.SpaceAfter = 2;
        foreach (var ligne in new[]
        {
            string.Join(" · ", new[] { e.FormeJuridique, e.Capital is null ? null : $"Capital social : {DocumentsPdf.DH(e.Capital.Value)}" }.Where(x => x is not null)),
            string.Join(", ", new[] { e.Siege, e.Ville }.Where(x => x is not null)) is { Length: > 0 } siege ? $"Siège social : {siege}" : "",
            string.Join(" · ", new[] { e.Telephone is null ? null : $"Tél. {e.Telephone}", e.Email }.Where(x => x is not null)),
        }.Where(x => x.Length > 0))
        {
            var p = id.AddParagraph(ligne); p.Format.Font.Size = 8.5; p.Format.Font.Color = couleurCoord; p.Format.LineSpacingRule = LineSpacingRule.Multiple; p.Format.LineSpacing = 1.1;
        }

        var d = r.Cells[i];
        var (titre, etat) = Etat(type);
        var pt = d.AddParagraph(Espace(titre)); pt.Format.Alignment = ParagraphAlignment.Right;
        pt.Format.Font.Name = Polices.Fine; pt.Format.Font.Size = TailleTitre(Espace(titre), droite); pt.Format.Font.Color = surFonce ? Blanc : c.Fonce;
        if (etat is not null)
        {
            var pe = d.AddParagraph(etat); pe.Format.Alignment = ParagraphAlignment.Right; pe.Format.Font.Name = Polices.DemiGras; pe.Format.Font.Size = 8.5;
            pe.Format.Font.Color = surFonce ? c.Clair : Regex.IsMatch(etat, "ANNUL|REJET") ? Rouge : GrisDoux;
        }
        var pn = d.AddParagraph(numero); pn.Format.Alignment = ParagraphAlignment.Right; pn.Format.Font.Name = Polices.Chasse; pn.Format.Font.Size = 10.5; pn.Format.SpaceBefore = 2;
        pn.Format.Font.Color = surFonce ? Blanc : Texte;
        if (complement is not null)
        {
            var pc = d.AddParagraph(complement); pc.Format.Alignment = ParagraphAlignment.Right; pc.Format.Font.Size = 8.5; pc.Format.Font.Color = couleurCoord;
        }
        if (pastille is not null)
        {
            // Pastille de date : fond clair, texte foncé, largeur ajustée au texte (retrait à gauche, le fond s'arrête au bord droit).
            var largeurPastille = Math.Min(droite, Mesure(pastille, Polices.DemiGras, 8.5) / 72 * 2.54 + 0.5);
            var pp = d.AddParagraph(pastille); pp.Format.Alignment = ParagraphAlignment.Center; pp.Format.Font.Name = Polices.DemiGras; pp.Format.Font.Size = 8.5; pp.Format.Font.Color = c.Fonce;
            pp.Format.LeftIndent = Cm(droite - largeurPastille); pp.Format.SpaceBefore = 7;
            pp.Format.Shading.Color = c.Clair; pp.Format.Borders.Width = 2.5; pp.Format.Borders.Color = c.Clair; pp.Format.Borders.Distance = 0;
        }

        // Pied de page : filet (trait clair épais pour le bandeau), mentions légales sur une ligne, pagination.
        var mentions = string.Join(" · ", new[]
        {
            $"{e.RaisonSociale}{(e.FormeJuridique is null ? "" : $" {e.FormeJuridique}")}",
            e.Ice is null ? null : $"ICE {e.Ice}",
            e.Rc is null ? null : $"RC {e.Rc}{(e.TribunalRc is null ? "" : $" {e.TribunalRc}")}",
            e.IdentifiantFiscal is null ? null : $"IF {e.IdentifiantFiscal}",
            e.Patente is null ? null : $"TP {e.Patente}",
            e.Cnss is null ? null : $"CNSS {e.Cnss}",
        }.Where(x => x is not null));
        c.Pied(mentions, Largeur, bandeau);
        return c;
    }

    /// <summary>Document interne (journal de trésorerie) : barre fine de la couleur choisie, titre dans le corps, pied de page avec la pagination.</summary>
    internal static Charte Interne(ThemeEntite theme, string titre, bool paysage, string pied)
    {
        var (doc, s) = Nouveau(titre, null);
        var c = new Charte(doc, s, theme);
        if (paysage) { s.PageSetup.PageWidth = "29.7cm"; s.PageSetup.PageHeight = "21cm"; }
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = "1.5cm"; s.PageSetup.TopMargin = "1.6cm"; s.PageSetup.BottomMargin = "1.9cm"; s.PageSetup.FooterDistance = "0.8cm";
        c.Fond(s.Headers.Primary, paysage ? 29.7 : 21, 0.22, c.Fonce);
        c.Pied(pied, paysage ? 26.7 : 18, false);
        return c;
    }

    /// <summary>Aplat de couleur collé en haut de la page, derrière l'en-tête.</summary>
    private void Fond(HeaderFooter h, double largeurCm, double hauteurCm, Color couleur)
    {
        var f = h.AddTextFrame();
        f.RelativeHorizontal = RelativeHorizontal.Page; f.RelativeVertical = RelativeVertical.Page;
        f.Left = "0cm"; f.Top = "0cm"; f.Width = Cm(largeurCm); f.Height = Cm(hauteurCm);
        f.FillFormat.Color = couleur; f.LineFormat.Visible = false; f.WrapFormat.Style = WrapStyle.Through;
    }

    private void Pied(string mentions, double largeur, bool trait)
    {
        var t = S.Footers.Primary.AddTable();
        t.Borders.Visible = false; t.LeftPadding = 0; t.RightPadding = 0;
        t.AddColumn(Cm(largeur - 2.4)); t.AddColumn("2.4cm");
        var r = t.AddRow(); r.TopPadding = trait ? 7 : 6;
        foreach (var cell in new[] { r.Cells[0], r.Cells[1] }) { cell.Borders.Top.Width = trait ? 2.25 : 0.75; cell.Borders.Top.Color = trait ? Clair : Filet; }
        var g = r.Cells[0].AddParagraph(mentions); g.Format.Font.Size = 7.5; g.Format.Font.Color = GrisDoux;
        var p = r.Cells[1].AddParagraph(); p.Format.Alignment = ParagraphAlignment.Right; p.Format.Font.Size = 7.5; p.Format.Font.Color = GrisDoux;
        p.AddText("Page "); p.AddPageField(); p.AddText(" / "); p.AddNumPagesField();
    }

    /// <summary>Sépare un état final entre parenthèses (« FACTURE (ANNULÉ) ») du type de document.</summary>
    private static (string, string?) Etat(string type) =>
        EtatFinal().Match(type) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : (type, null);

    [GeneratedRegex(@"^(.+) \(([^()]+)\)$")]
    private static partial Regex EtatFinal();

    /// <summary>Capitales fines et espacées : MigraDoc n'a pas d'interlettrage, une espace fine sépare les lettres.</summary>
    private static string Espace(string texte) => string.Join(" ", texte.ToCharArray());

    /// <summary>Plus grand corps (22 pt au plus, 11 pt au moins) qui tient le type du document sur une ligne.</summary>
    private static double TailleTitre(string texte, double largeurCm)
    {
        var dispo = largeurCm / 2.54 * 72 - 2;
        for (var t = 22.0; t > 11; t -= 0.5)
            if (Mesure(texte, Polices.Fine, t) <= dispo) return t;
        return 11;
    }

    private static double Mesure(string texte, string famille, double taille)
    {
        Polices.Installer();
        using var g = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
        return g.MeasureString(texte, new XFont(famille, taille)).Width;
    }

    private static (double, double) TailleImage(byte[] octets)
    {
        try
        {
            using var ms = new MemoryStream(octets);
            using var img = XImage.FromStream(ms);
            return (Math.Max(1, img.PixelWidth), Math.Max(1, img.PixelHeight));
        }
        catch { return (1, 1); }
    }

    // ---------- Éléments du corps ----------

    /// <summary>Petit intitulé demi-gras dans la couleur foncée (« Facturé à », « Références », « Paiement »...).</summary>
    internal Paragraph Etiquette(Cell cellule, string texte)
    {
        var p = cellule.AddParagraph(texte); p.Format.Font.Name = Polices.DemiGras; p.Format.Font.Size = 8; p.Format.Font.Color = Fonce; p.Format.SpaceAfter = 3;
        return p;
    }

    /// <summary>Bloc du client à gauche (trait foncé de 2 px) et des références du document à droite (trait gris).</summary>
    internal void Parties(string etiquette, string client, string? adresse, string? identifiants, IReadOnlyList<(string, string)> refs)
    {
        var t = S.AddTable();
        t.Borders.Visible = false; t.LeftPadding = 0; t.RightPadding = 0;
        const double gouttiere = 0.6, moitie = (Largeur - gouttiere) / 2;
        t.AddColumn(Cm(moitie)); t.AddColumn(Cm(gouttiere)); t.AddColumn(Cm(moitie));
        var r = t.AddRow(); r.TopPadding = 6;
        r.Cells[0].Borders.Top.Width = 1.5; r.Cells[0].Borders.Top.Color = Fonce;
        r.Cells[2].Borders.Top.Width = 1.5; r.Cells[2].Borders.Top.Color = FiletFort;

        var g = r.Cells[0];
        Etiquette(g, etiquette);
        var nom = g.AddParagraph(client); nom.Format.Font.Name = Polices.DemiGras; nom.Format.Font.Size = 10.5; nom.Format.SpaceAfter = 1;
        if (adresse is not null) { var p = g.AddParagraph(adresse); p.Format.Font.Color = Gris; }
        if (identifiants is not null) { var p = g.AddParagraph(identifiants); p.Format.Font.Color = Gris; }

        var d = r.Cells[2];
        Etiquette(d, "Références");
        if (refs.Count > 0)
        {
            var rt = d.Elements.AddTable(); rt.Borders.Visible = false; rt.LeftPadding = 0; rt.RightPadding = 4;
            rt.AddColumn("3.1cm"); rt.AddColumn(Cm(moitie - 3.1));
            foreach (var (label, valeur) in refs)
            {
                var rr = rt.AddRow(); rr.BottomPadding = 1.5;
                var l = rr.Cells[0].AddParagraph(label); l.Format.Font.Color = GrisDoux;
                var v = rr.Cells[1].AddParagraph(valeur); v.Format.Font.Name = Polices.DemiGras;
            }
        }
        S.AddParagraph().Format.SpaceAfter = "0.25cm";
    }

    /// <summary>Tableau de lignes : en-tête sur fond clair en texte foncé, nombres alignés à droite. La colonne de référence peut passer en chasse fixe.</summary>
    internal Table Tableau((double Largeur, string Titre, bool Droite)[] colonnes, bool referenceEnChasse = false, Section? section = null)
    {
        var t = (section ?? S).AddTable();
        t.Borders.Visible = false; t.LeftPadding = 5; t.RightPadding = 5; t.Rows.LeftIndent = 0;
        foreach (var c in colonnes) t.AddColumn(Cm(c.Largeur)).Format.Alignment = c.Droite ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        if (referenceEnChasse) { t.Columns[0].Format.Font.Name = Polices.Chasse; t.Columns[0].Format.Font.Size = 8; }
        var h = t.AddRow(); h.HeadingFormat = true; h.Shading.Color = Clair; h.TopPadding = 4.5; h.BottomPadding = 4.5; h.VerticalAlignment = VerticalAlignment.Center;
        for (var i = 0; i < colonnes.Length; i++)
        {
            var p = h.Cells[i].AddParagraph(colonnes[i].Titre); p.Format.Font.Color = Fonce; p.Format.Font.Name = Polices.DemiGras; p.Format.Font.Size = 8.5;
        }
        return t;
    }

    /// <summary>Ligne de tableau séparée de la suivante par un filet gris clair de 1 px ; la colonne des totaux HT est en demi-gras.</summary>
    internal static Row Ligne(Table t, params string[] cellules) => LigneAvecGras(t, -1, cellules);

    internal static Row LigneAvecGras(Table t, int colonneGras, params string[] cellules)
    {
        var r = t.AddRow(); r.TopPadding = 4.5; r.BottomPadding = 4.5; r.Borders.Bottom.Width = 0.75; r.Borders.Bottom.Color = Filet;
        for (var i = 0; i < cellules.Length; i++)
        {
            var p = r.Cells[i].AddParagraph(cellules[i]);
            if (i == colonneGras) p.Format.Font.Name = Polices.DemiGras;
        }
        return r;
    }

    /// <summary>
    /// Totaux à droite, montant en lettres à gauche. Total final en cartouche plein foncé, texte blanc (<paramref name="plein"/>,
    /// facture et pièces de règlement) ou sur fond clair avec un filet foncé à gauche (devis, livraison).
    /// </summary>
    internal void Totaux(IReadOnlyList<(string, string)> lignes, string titreTotal, string total, bool plein, string? amorceLettres = null, decimal? montantLettres = null)
    {
        S.AddParagraph().Format.SpaceAfter = "0.15cm";
        const double droite = 10.0, gauche = Largeur - droite - 0.6;
        var t = S.AddTable();
        t.KeepTogether = true; t.Borders.Visible = false; t.LeftPadding = 0; t.RightPadding = 0;
        t.AddColumn(Cm(gauche)); t.AddColumn("0.6cm"); t.AddColumn(Cm(droite));
        var r = t.AddRow();
        if (amorceLettres is not null && montantLettres is not null)
        {
            var a = r.Cells[0].AddParagraph(amorceLettres.TrimEnd(' ', ':')); a.Format.Font.Color = Gris; a.Format.SpaceBefore = 4;
            var m = r.Cells[0].AddParagraph(EnLettres.Montant(montantLettres.Value) + ".");
            m.Format.Font.Bold = true; m.Format.Font.Italic = true;
        }

        var x = r.Cells[2].Elements.AddTable();
        x.Borders.Visible = false; x.LeftPadding = 3; x.RightPadding = 3;
        x.AddColumn("5.9cm"); x.AddColumn("4.1cm").Format.Alignment = ParagraphAlignment.Right;
        for (var i = 0; i < lignes.Count; i++)
        {
            var (label, valeur) = lignes[i];
            var l = x.AddRow(); l.TopPadding = 4; l.BottomPadding = 4;
            if (i == lignes.Count - 1) { l.Borders.Bottom.Width = 0.75; l.Borders.Bottom.Color = Filet; }
            l.Cells[0].AddParagraph(label).Format.Font.Color = Gris;
            l.Cells[1].AddParagraph(valeur).Format.Font.Name = Polices.DemiGras;
        }
        if (lignes.Count > 0) x.AddRow().Height = "0.2cm";
        var f = x.AddRow(); f.TopPadding = 8; f.BottomPadding = 8; f.VerticalAlignment = VerticalAlignment.Center;
        f.Shading.Color = plein ? Fonce : Clair;
        if (!plein) { f.Cells[0].Borders.Left.Width = 3; f.Cells[0].Borders.Left.Color = Fonce; }
        var couleur = plein ? Blanc : Fonce;
        var lt = f.Cells[0].AddParagraph(titreTotal); lt.Format.Font.Name = Polices.DemiGras; lt.Format.Font.Color = couleur; lt.Format.LeftIndent = "0.15cm";
        var vt = f.Cells[1].AddParagraph(total); vt.Format.Font.Bold = true; vt.Format.Font.Size = 11.5; vt.Format.Font.Color = couleur; vt.Format.RightIndent = "0.1cm";
        S.AddParagraph().Format.SpaceAfter = "0.2cm";
    }

    /// <summary>Encadré sur fond gris très clair (conditions de paiement, détail du règlement, synthèse) ; renvoie la cellule de contenu.</summary>
    internal Cell BlocFond(string titre, double largeur = Largeur)
    {
        S.AddParagraph().Format.SpaceAfter = "0.15cm";
        var t = S.AddTable();
        t.Borders.Visible = false; t.LeftPadding = 9; t.RightPadding = 9; t.Rows.LeftIndent = 0; t.KeepTogether = true;
        t.AddColumn(Cm(largeur));
        var r = t.AddRow(); r.Shading.Color = FondGris; r.TopPadding = 8; r.BottomPadding = 8;
        Etiquette(r.Cells[0], titre);
        return r.Cells[0];
    }

    /// <summary>« Libellé : valeur », libellé gris, valeur en demi-gras.</summary>
    internal static void Mention(Paragraph p, string label, string valeur)
    {
        p.Format.SpaceAfter = 2;
        p.AddFormattedText($"{label} : ", new Font { Color = GrisDoux });
        p.AddFormattedText(valeur, new Font(Polices.DemiGras));
    }

    /// <summary>Titre de rubrique dans le corps (articles du contrat, conditions d'offre).</summary>
    internal Paragraph Rubrique(string texte, string avant = "0.4cm")
    {
        var x = S.AddParagraph(texte); x.Format.Font.Name = Polices.DemiGras; x.Format.Font.Size = 10; x.Format.Font.Color = Fonce;
        x.Format.SpaceBefore = avant; x.Format.SpaceAfter = "0.1cm"; x.Format.KeepWithNext = true;
        return x;
    }

    /// <summary>Grand titre centré dans le corps (attestation, bordereau, fiche, conditions d'offre).</summary>
    internal Paragraph TitreCorps(string texte, string avant = "0.2cm", string apres = "0.35cm")
    {
        var x = S.AddParagraph(texte); x.Format.Font.Name = Polices.DemiGras; x.Format.Font.Size = 14; x.Format.Font.Color = Fonce; x.Format.Alignment = ParagraphAlignment.Center;
        x.Format.SpaceBefore = avant; x.Format.SpaceAfter = apres; x.Format.KeepWithNext = true;
        return x;
    }

    /// <summary>Mention légale en petit, en gris (retard de paiement, exonération).</summary>
    internal Paragraph PetiteMention(string texte)
    {
        var m = S.AddParagraph(texte); m.Format.SpaceBefore = "0.3cm"; m.Format.Font.Size = 8; m.Format.Font.Color = GrisDoux;
        return m;
    }

    /// <summary>Avis d'annulation, en rouge.</summary>
    internal Paragraph Annulation(string texte)
    {
        var p = S.AddParagraph(texte); p.Format.SpaceBefore = "0.3cm"; p.Format.Font.Bold = true; p.Format.Font.Color = Rouge;
        return p;
    }

    /// <summary>Signature électronique encadrée : QR code de vérification, signataire et date, place du cachet à apposer après impression.</summary>
    internal void Signature(string par, DateTime le, string lien, string quoi, string cachetLabel = "Cachet de la société")
    {
        S.AddParagraph().Format.SpaceAfter = "0.15cm";
        var t = S.AddTable();
        t.KeepTogether = true; t.LeftPadding = 8; t.RightPadding = 8; t.Rows.LeftIndent = 0; t.Borders.Visible = false;
        t.AddColumn("3.0cm"); t.AddColumn(Cm(Largeur - 3.0 - 5.2)); t.AddColumn("5.2cm");
        var r = t.AddRow(); r.Height = "2.6cm"; r.TopPadding = 6; r.BottomPadding = 6;
        // Un seul cadre autour du bloc, et un filet avant la place du cachet.
        for (var i = 0; i < 3; i++)
        {
            var b = r.Cells[i].Borders;
            b.Top.Width = b.Bottom.Width = 0.75; b.Top.Color = b.Bottom.Color = Filet;
            if (i == 0) { b.Left.Width = 0.75; b.Left.Color = Filet; }
            if (i == 2) { b.Left.Width = b.Right.Width = 0.75; b.Left.Color = b.Right.Color = Filet; }
        }
        r.Cells[0].VerticalAlignment = VerticalAlignment.Center;
        using (var gen = new QRCoder.QRCodeGenerator())
        using (var data = gen.CreateQrCode(lien, QRCoder.QRCodeGenerator.ECCLevel.M))
        {
            var img = r.Cells[0].AddImage("base64:" + Convert.ToBase64String(new QRCoder.BitmapByteQRCode(data).GetGraphic(8)));
            img.Width = "2.1cm"; img.LockAspectRatio = true;
        }
        var c = r.Cells[1]; c.VerticalAlignment = VerticalAlignment.Center;
        Etiquette(c, "Signature électronique");
        var signe = c.AddParagraph(); signe.AddText("Signé électroniquement par "); signe.AddFormattedText(par, TextFormat.Bold);
        signe.AddText(" le "); signe.AddFormattedText(DocumentsPdf.Maroc(le).ToString("dd/MM/yyyy 'à' HH:mm"), TextFormat.Bold); signe.AddText(".");
        var aide = c.AddParagraph($"Scannez le QR code pour vérifier l'authenticité de {quoi}."); aide.Format.Font.Size = 8.5; aide.Format.Font.Color = Gris; aide.Format.SpaceBefore = 3;
        var url = c.AddParagraph(lien); url.Format.Font.Size = 7; url.Format.Font.Color = GrisDoux; url.Format.SpaceBefore = 2;
        var cachet = r.Cells[2].AddParagraph(cachetLabel); cachet.Format.Font.Size = 8; cachet.Format.Font.Color = GrisDoux;
    }

    /// <summary>Cases de signature manuscrite et de cachet, apposés après impression.</summary>
    internal void Cases(string hauteur, params string[] libelles)
    {
        S.AddParagraph().Format.SpaceAfter = "0.2cm";
        var t = S.AddTable(); t.KeepTogether = true; t.Borders.Width = 0.75; t.Borders.Color = Filet; t.LeftPadding = 8; t.RightPadding = 8; t.Rows.LeftIndent = 0;
        foreach (var _ in libelles) t.AddColumn(Cm(Largeur / libelles.Length));
        var r = t.AddRow(); r.Height = hauteur; r.TopPadding = 8;
        for (var i = 0; i < libelles.Length; i++)
        {
            var x = r.Cells[i].AddParagraph(libelles[i]); x.Format.Font.Name = Polices.DemiGras; x.Format.Font.Size = 8; x.Format.Font.Color = GrisDoux;
        }
    }

    internal byte[] Rendu()
    {
        var rendu = new PdfDocumentRenderer { Document = Doc };
        rendu.RenderDocument();
        using var ms = new MemoryStream();
        rendu.PdfDocument.Save(ms);
        return ms.ToArray();
    }
}
