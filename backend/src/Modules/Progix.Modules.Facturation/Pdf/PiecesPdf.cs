using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// Mise en page des pièces sans signature électronique tenues par les autres modules (bon de commande fournisseur, ordres de fabrication) :
/// même charte que les documents émis, couleur de la société émettrice, cases de signature manuscrite à la place du QR code.
/// </summary>
public static class PiecesPdf
{
    public static byte[] Generer(PiecePdf p, ParametresEntite e)
    {
        var c = Charte.Ouvrir(e, p.Type, p.Numero, p.Pastille, complement: p.Complement);
        if (p.EtiquetteTiers is not null) c.Parties(p.EtiquetteTiers, p.TiersNom ?? "", p.TiersAdresse, p.TiersIdentifiants, p.References.Select(x => (x.Key, x.Value)).ToList());
        else if (p.References.Count > 0)
        {
            var bloc = c.BlocFond("Références");
            foreach (var x in p.References) Charte.Mention(bloc.AddParagraph(), x.Key, x.Value);
            c.S.AddParagraph().Format.SpaceAfter = "0.1cm";
        }

        if (p.Detail is { Count: > 0 })
        {
            var bloc = c.BlocFond(p.TitreDetail ?? "Détail");
            foreach (var x in p.Detail) Charte.Mention(bloc.AddParagraph(), x.Key, x.Value);
            c.S.AddParagraph().Format.SpaceAfter = "0.1cm";
        }

        foreach (var t in p.Tableaux)
        {
            if (t.Titre is not null) c.Rubrique(t.Titre, "0.3cm");
            var total = t.Colonnes.Sum(x => x.Largeur);
            var tableau = c.Tableau(t.Colonnes.Select(x => (Math.Round(x.Largeur / total * Charte.Largeur, 2), x.Titre, x.Droite)).ToArray());
            foreach (var l in t.Lignes) Charte.LigneAvecGras(tableau, t.ColonneGras, [.. l]);
            if (t.Lignes.Count == 0 && t.Vide is not null)
            {
                var r = tableau.AddRow(); r.TopPadding = 5; r.BottomPadding = 5;
                r.Cells[0].MergeRight = t.Colonnes.Count - 1;
                r.Cells[0].AddParagraph(t.Vide).Format.Font.Color = Charte.GrisDoux;
            }
        }

        if (p.Totaux is { } tot)
            c.Totaux(tot.Lignes.Select(x => (x.Key, x.Value)).ToList(), tot.Titre, tot.Total, tot.Plein, tot.AmorceLettres, tot.MontantLettres);
        if (p.Notes is not null)
        {
            var n = c.S.AddParagraph(p.Notes); n.Format.SpaceBefore = "0.25cm"; n.Format.Font.Italic = true; n.Format.Font.Color = Charte.Gris;
        }
        if (p.Annulation is not null) c.Annulation(p.Annulation);
        if (p.Cases is { Count: > 0 }) c.Cases("3cm", [.. p.Cases]);
        return c.Rendu();
    }
}
