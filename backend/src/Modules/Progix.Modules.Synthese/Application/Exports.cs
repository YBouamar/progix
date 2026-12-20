using System.Globalization;
using ClosedXML.Excel;
using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;
using T = Progix.Modules.Synthese.Domain.TypesColonne;

namespace Progix.Modules.Synthese.Application;

/// <summary>Formats français d'une valeur d'état et exports (PDF par la charte des documents, classeur Excel).</summary>
public static class Exports
{
    private static readonly CultureInfo Fr = new("fr-FR");

    /// <summary>Nombre à la française, espaces insécables remplacés par des espaces simples (PDF et cartes).</summary>
    private static string N(decimal v, int decimales = 2) => v.ToString($"N{decimales}", Fr).Replace(' ', ' ').Replace(' ', ' ');

    /// <summary>Valeur affichée d'une cellule ; un nombre nul reste vide dans une colonne à total, pour alléger les lignes.</summary>
    public static string Texte(object? v, string type) => v switch
    {
        null => "",
        string s => s,
        DateOnly d => d.ToString("dd/MM/yyyy"),
        DateTime d => d.ToString("dd/MM/yyyy"),
        _ when type == T.Entier => N(Calculs.EnDecimal(v), 0),
        _ when type == T.Jours => $"{N(Calculs.EnDecimal(v), Calculs.EnDecimal(v) % 1 == 0 ? 0 : 1)} j",
        _ when type == T.Pourcentage => $"{N(Calculs.EnDecimal(v), 1)} %",
        _ when type == T.Surface => N(Calculs.EnDecimal(v)),
        _ => N(Calculs.EnDecimal(v)),
    };

    public static string Indicateur(IndicateurEtat i) => i.Valeur is not { } v ? "Sans objet" : i.Type switch
    {
        T.Montant => $"{N(v)} DH",
        T.Surface => $"{N(v)} m²",
        _ => Texte(v, i.Type),
    };

    /// <summary>
    /// État mis en forme pour l'impression (module Facturation) : rappel des critères, tableau, sous-totaux et total ; les indicateurs ne sont imprimés
    /// que pour les autres états (les états de la liste n'en ont pas, comme dans l'ancien logiciel).
    /// </summary>
    public static EtatPdf VersPdf(EtatSynthese e, string editePar) => new(e.Entite, e.Titre, e.Filtres, editePar, e.Paysage,
        e.Theme == CatalogueEtats.PartieListe ? [] : e.Indicateurs.Select(i => new KeyValuePair<string, string>(i.Libelle, Indicateur(i))).ToList(),
        e.Sections.Select(s =>
        {
            var totaux = s.Totaux;
            var n = s.Nombre;
            IReadOnlyList<string>? total = totaux.Count == 0 ? null
                : s.Colonnes.Select((c, i) => totaux.TryGetValue(c.Cle, out var t) ? Texte(t, c.Type) : i == 0 ? $"Total ({n} ligne{(n > 1 ? "s" : "")})" : "").ToList();
            var sousTotaux = s.Lignes.Select((l, i) => (l, i)).Where(x => !x.l.Ordinaire).Select(x => x.i).ToHashSet();
            return new SectionEtatPdf(s.Titre,
                s.Colonnes.Select(c => new ColonneEtatPdf(c.Titre, c.Largeur, T.Numerique(c.Type), c.Type is T.Date or T.Entite || c.Cle is "mesure" or "article")).ToList(),
                // Comme dans les états de l'ancien logiciel, un montant nul d'une ligne ordinaire reste vide (« Montant réglé » d'une facture non réglée).
                s.Lignes.Select(l => (IReadOnlyList<string>)s.Colonnes.Select(c => l.Ordinaire && c.Total && l.Valeurs.GetValueOrDefault(c.Cle) is { } v and not string
                    && Calculs.EnDecimal(v) == 0 ? "" : Texte(l.Valeurs.GetValueOrDefault(c.Cle), c.Type)).ToList()).ToList(), total, s.Vide,
                sousTotaux.Count == 0 ? null : sousTotaux);
        }).ToList());

    /// <summary>Classeur Excel : une feuille par tableau (indicateurs et filtres en tête de la première), totaux en formules.</summary>
    public static byte[] Excel(EtatSynthese e)
    {
        using var wb = new XLWorkbook();
        var noms = new HashSet<string>();
        for (var n = 0; n < e.Sections.Count; n++)
        {
            var s = e.Sections[n];
            var nom = Feuille(s.Titre ?? (n == 0 ? "État" : $"Tableau {n + 1}"), noms);
            var ws = wb.AddWorksheet(nom);
            ws.Cell(1, 1).Value = s.Titre is null || n == 0 ? e.Titre : $"{e.Titre} : {s.Titre}";
            ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(2, 1).Value = string.Join("   ", e.Filtres);
            ws.Cell(3, 1).Value = $"Édité le {DateTime.UtcNow.AddHours(1):dd/MM/yyyy 'à' HH:mm}";
            ws.Cell(3, 1).Style.Font.Italic = true;
            var ligne = 5;
            if (n == 0 && e.Indicateurs.Count > 0)
            {
                foreach (var i in e.Indicateurs)
                {
                    ws.Cell(ligne, 1).Value = i.Libelle;
                    if (i.Valeur is { } v) { ws.Cell(ligne, 2).Value = v; ws.Cell(ligne, 2).Style.NumberFormat.Format = Format(i.Type); }
                    ligne++;
                }
                ws.Range(5, 1, ligne - 1, 1).Style.Font.Bold = true;
                ligne++;
            }
            var entete = ligne;
            for (var c = 0; c < s.Colonnes.Count; c++) ws.Cell(entete, c + 1).Value = s.Colonnes[c].Titre;
            var plage = ws.Range(entete, 1, entete, s.Colonnes.Count);
            plage.Style.Font.Bold = true; plage.Style.Fill.BackgroundColor = XLColor.FromHtml("#E4E4E4");
            plage.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            var r = entete + 1;
            var debutGroupe = r;
            foreach (var l in s.Lignes)
            {
                if (!l.Ordinaire)
                {
                    // Sous-total d'un groupe : SOUS.TOTAL ignore les autres sous-totaux, le total de la section ne les compte pas deux fois.
                    ws.Cell(r, 1).Value = l.Valeurs.GetValueOrDefault(s.Colonnes[0].Cle)?.ToString() ?? "Sous-total";
                    for (var c = 0; c < s.Colonnes.Count; c++)
                    {
                        var col = s.Colonnes[c];
                        if (col.Total && r > debutGroupe)
                        {
                            var lettre = ws.Column(c + 1).ColumnLetter();
                            ws.Cell(r, c + 1).FormulaA1 = $"SUBTOTAL(9,{lettre}{debutGroupe}:{lettre}{r - 1})";
                        }
                        else if (c > 0 && l.Valeurs.GetValueOrDefault(col.Cle) is { } v and not string) ws.Cell(r, c + 1).Value = Calculs.EnDecimal(v);
                        if (TypesColonne.Numerique(col.Type)) ws.Cell(r, c + 1).Style.NumberFormat.Format = Format(col.Type);
                    }
                    ws.Range(r, 1, r, s.Colonnes.Count).Style.Font.Bold = true;
                    ws.Range(r, 1, r, s.Colonnes.Count).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEEEEE");
                    r++;
                    debutGroupe = r;
                    continue;
                }
                for (var c = 0; c < s.Colonnes.Count; c++)
                {
                    var col = s.Colonnes[c];
                    var cell = ws.Cell(r, c + 1);
                    switch (l.Valeurs.GetValueOrDefault(col.Cle))
                    {
                        case null: break;
                        case DateOnly d: cell.Value = d.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd/mm/yyyy"; break;
                        case string t: cell.Value = col.Type == T.Entite ? CatalogueEtats.LibelleEntite(t) : t; break;
                        case var v: cell.Value = Calculs.EnDecimal(v); cell.Style.NumberFormat.Format = Format(col.Type); break;
                    }
                }
                r++;
            }
            if (s.Lignes.Count == 0) { ws.Cell(r, 1).Value = s.Vide; ws.Cell(r, 1).Style.Font.Italic = true; r++; }
            else if (s.Colonnes.Any(c => c.Total))
            {
                ws.Cell(r, 1).Value = "Total";
                for (var c = 0; c < s.Colonnes.Count; c++)
                    if (s.Colonnes[c].Total)
                    {
                        var lettre = ws.Column(c + 1).ColumnLetter();
                        // Une formule plutôt qu'un total figé : il suit les lignes si le classeur est retouché ; SOUS.TOTAL ignore les sous-totaux.
                        ws.Cell(r, c + 1).FormulaA1 = $"SUBTOTAL(9,{lettre}{entete + 1}:{lettre}{r - 1})";
                        ws.Cell(r, c + 1).Style.NumberFormat.Format = Format(s.Colonnes[c].Type);
                    }
                ws.Range(r, 1, r, s.Colonnes.Count).Style.Font.Bold = true;
                ws.Range(r, 1, r, s.Colonnes.Count).Style.Fill.BackgroundColor = XLColor.FromHtml("#E9EBEF");
                ws.Range(entete, 1, r - 1, s.Colonnes.Count).SetAutoFilter();
            }
            ws.SheetView.FreezeRows(entete);
            ws.Columns().AdjustToContents(entete, r);
            foreach (var c in ws.ColumnsUsed()) if (c.Width > 60) c.Width = 60;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static string Format(string type) => type switch
    {
        T.Entier => "#,##0",
        T.Pourcentage => "0.0\" %\"",
        T.Jours => "0\" j\"",
        T.Date => "dd/mm/yyyy",
        _ => "#,##0.00",
    };

    /// <summary>Nom de feuille Excel valide (31 caractères, sans caractères interdits), unique dans le classeur.</summary>
    private static string Feuille(string titre, HashSet<string> pris)
    {
        var nom = new string(titre.Where(c => !"[]:*?/\\".Contains(c)).ToArray());
        if (nom.Length > 28) nom = nom[..28];
        var final = nom; var i = 2;
        while (!pris.Add(final)) final = $"{nom} {i++}";
        return final;
    }

    /// <summary>Nom de fichier : « synthese-reglements-2026-12-17 ».</summary>
    public static string NomFichier(EtatSynthese e) => $"synthese-{e.Code}-{DateTime.UtcNow.AddHours(1):yyyy-MM-dd}";
}
