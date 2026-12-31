using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

/// <summary>Dalle visée par la trame des poutres : ligne du devis, ou dalle de la pré-exécution.</summary>
internal record DallePoutres(Guid Id, string Reference, string Emplacement, IReadOnlyList<PoutreLigne> Poutres);

/// <summary>
/// Trame Excel des poutres (2026-12-31) : une ligne par poutre, inspirée du fichier « ancrage poutre » du client, dont les en-têtes sont aussi lus.
/// L'import n'enregistre rien et ne reprend aucune formule : il relit les saisies, recalcule les prix, et l'écran les reporte dans la grille.
/// </summary>
internal static partial class TramePoutres
{
    private const string Feuille = "Poutres", FeuilleTotaux = "Totaux";
    /// <summary>Lignes vides d'une dalle sans poutre, et lignes libres en fin de trame.</summary>
    private const int LignesParDalle = 3, LignesLibres = 20;

    [GeneratedRegex(@"^(anc|ancrages?|gaines?)\s*(\d{1,2})$")]
    private static partial Regex Systeme();

    public static byte[] Trame(IReadOnlyList<DallePoutres> dalles, decimal coefficient)
    {
        var types = dalles.SelectMany(d => d.Poutres).SelectMany(p => p.Systemes.Select(s => s.Torons)).Union(SystemesAncrage.Torons).OrderDescending().ToList();
        var lignes = dalles.SelectMany(d => d.Poutres.Count > 0
            ? d.Poutres.Select(p => (Dalle: d.Reference, Poutre: (PoutreLigne?)p))
            : Enumerable.Repeat((Dalle: d.Reference, Poutre: (PoutreLigne?)null), LignesParDalle)).ToList();
        var derniere = 1 + lignes.Count + LignesLibres;
        var gris = XLColor.FromHtml("#EEF1F8");
        string Col(int c) => XLHelper.GetColumnLetterFromNumber(c);
        const int colAnc = 5;
        int colGaine = colAnc + types.Count, colPoids = colGaine + types.Count, colRatio = colPoids + 1, colPrix = colPoids + 2;
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(Feuille);
        var tot = wb.AddWorksheet(FeuilleTotaux);

        void Entete(IXLRange r)
        {
            r.Style.Font.Bold = true; r.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B2A6B"); r.Style.Font.FontColor = XLColor.White;
        }

        // Onglet Totaux : le coefficient (cellule nommée) et le total de chaque dalle.
        tot.Cell(1, 1).Value = "Coefficient";
        tot.Cell(1, 2).Value = coefficient;
        tot.Cell(1, 2).Style.Fill.BackgroundColor = gris;
        tot.Cell(1, 1).Style.Font.Bold = true;
        wb.DefinedNames.Add("Coefficient", tot.Range("B1:B1"));
        string[] titresTotaux = ["Dalle", "Niveau", "Poutres", "Total HT (DH)"];
        for (var c = 0; c < titresTotaux.Length; c++) tot.Cell(3, c + 1).Value = titresTotaux[c];
        Entete(tot.Range(3, 1, 3, 4));
        var fin = Math.Max(derniere, 2000);
        string Plage(int c) => $"{Feuille}!${Col(c)}$2:${Col(c)}${fin}";
        for (var i = 0; i < dalles.Count; i++)
        {
            var r = i + 4;
            tot.Cell(r, 1).Value = dalles[i].Reference; tot.Cell(r, 2).Value = dalles[i].Emplacement;
            tot.Cell(r, 3).FormulaA1 = $"COUNTIFS({Plage(1)},A{r},{Plage(3)},\"?*\")";
            tot.Cell(r, 4).FormulaA1 = $"SUMIF({Plage(1)},A{r},{Plage(colPrix)})";
        }
        var finTotaux = Math.Max(4, dalles.Count + 3);
        tot.Cell(finTotaux + 1, 1).Value = "Total";
        tot.Cell(finTotaux + 1, 3).FormulaA1 = $"SUM(C4:C{finTotaux})";
        tot.Cell(finTotaux + 1, 4).FormulaA1 = $"SUM(D4:D{finTotaux})";
        tot.Row(finTotaux + 1).Style.Font.Bold = true;
        tot.Range(4, 4, finTotaux + 1, 4).Style.NumberFormat.Format = "#,##0.00";
        tot.Column(1).Width = 26; tot.Column(2).Width = 28; tot.Column(3).Width = 10; tot.Column(4).Width = 18;

        // Onglet Poutres : en-têtes sur la première ligne, lus tels quels à l'import.
        string[] titres =
        [
            "Dalle", "Niveau", "Poutre", "Longueur (m)",
            .. types.Select(t => $"ANC {t}"), .. types.Select(t => $"GAINE {t}"),
            "Poids (kg)", "Ratio (kg/ml)", "Prix HT (DH)",
        ];
        for (var c = 0; c < titres.Length; c++) ws.Cell(1, c + 1).Value = titres[c];
        Entete(ws.Range(1, 1, 1, titres.Length));
        for (var r = 2; r <= derniere; r++)
        {
            var (dalle, p) = r - 2 < lignes.Count ? lignes[r - 2] : ("", null);
            if (dalle.Length > 0) ws.Cell(r, 1).Value = dalle;
            ws.Cell(r, 2).FormulaA1 = $"IFERROR(INDEX({FeuilleTotaux}!$B$4:$B${finTotaux},MATCH(A{r},{FeuilleTotaux}!$A$4:$A${finTotaux},0))&\"\",\"\")";
            if (p is not null)
            {
                ws.Cell(r, 3).Value = p.Nom;
                void Poser(int c, decimal v) { if (v != 0) ws.Cell(r, c).Value = v; }
                Poser(4, p.Longueur); Poser(colPoids, p.Poids);
                for (var k = 0; k < types.Count; k++)
                    if (p.Systemes.FirstOrDefault(s => s.Torons == types[k]) is { } s) { Poser(colAnc + k, s.Ancrages); Poser(colGaine + k, s.Gaine); }
            }
            var poids = $"{Col(colPoids)}{r}";
            ws.Cell(r, colRatio).FormulaA1 = $"IF(AND(N(D{r})>0,N({poids})>0),ROUND({poids}/D{r},2),\"\")";
            // La formule du serveur : (Σ ancrages × 100 × n + Σ gaines × tarif(n) + 1,05 × 12 × poids) × coefficient.
            var termes = types.Select((t, k) => $"{Col(colAnc + k)}{r}*100*{t}")
                .Concat(types.Select((t, k) => $"{Col(colGaine + k)}{r}*{Poutres.TarifGaine(t).ToString(CultureInfo.InvariantCulture)}"));
            var prix = $"({string.Join("+", termes)}+1.05*12*{poids})*Coefficient";
            ws.Cell(r, colPrix).FormulaA1 = $"IF(AND(C{r}=\"\",COUNT(E{r}:{poids})=0),\"\",{DevisImportEndpoints.Centime(prix)})";
        }
        // Liste par une plage nommée : elle reste lisible par tous les tableurs.
        wb.DefinedNames.Add("Dalles", tot.Range(4, 1, finTotaux, 1));
        ws.Range(2, 1, derniere, 1).CreateDataValidation().List("=Dalles", true);
        ws.Range(2, 2, derniere, 2).Style.Fill.BackgroundColor = gris;
        ws.Range(2, colRatio, derniere, colPrix).Style.Fill.BackgroundColor = gris;
        ws.Range(2, 3, derniere, 3).Style.NumberFormat.Format = "@";
        ws.Range(2, colRatio, derniere, colPrix).Style.NumberFormat.Format = "#,##0.00";
        ws.Column(1).Width = 24; ws.Column(2).Width = 24; ws.Column(3).Width = 16; ws.Column(4).Width = 13;
        ws.Columns(colAnc, colPoids - 1).Width = 9.5;
        ws.Column(colPoids).Width = 12; ws.Column(colRatio).Width = 13; ws.Column(colPrix).Width = 16;
        ws.SheetView.FreezeRows(1);
        ws.SheetView.FreezeColumns(3);

        var aide = wb.AddWorksheet("Aide");
        var exemple = Poutres.Prix([new SystemeLigne { Torons = 4, Ancrages = 2, Gaine = 28 }], 129, coefficient);
        string[] textes =
        [
            "Trame des poutres. Remplissez l'onglet « Poutres », une ligne par poutre, puis réimportez le fichier (Importer depuis Excel) et enregistrez.",
            "Dalle : choisissez la référence dans la liste ; le niveau s'affiche seul. Poutre : son nom, unique dans la dalle.",
            "Longueur : indicative, elle n'entre pas dans le prix. ANC n : nombre d'ancrages à n torons. GAINE n : longueur de gaine en mètres. Poids : aciers, en kg, obligatoire.",
            "Exemple : PPT N1, longueur 44, ANC 4 = 2, GAINE 4 = 28, poids 129 : " + $"{exemple.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} DH.",
            "Une dalle présente dans le fichier reçoit exactement ses poutres du fichier. Une dalle absente garde les siennes.",
            "Les colonnes grises sont calculées. À l'import, PROGIX relit les saisies et recalcule lui-même les prix, avec son coefficient.",
        ];
        for (var i = 0; i < textes.Length; i++) aide.Cell(i + 1, 1).Value = textes[i];
        aide.Column(1).Width = 150;
        ws.SetTabActive();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Lit une trame remplie, ou le fichier d'origine du client (nom de la poutre sous « NIVEAU », sans colonne « Dalle » : l'écran demande alors la dalle).
    /// Chaque ligne est contrôlée ; une seule erreur et l'écran n'importe rien.
    /// </summary>
    public static IResult Analyser(IFormFile fichier, IReadOnlyList<DallePoutres> cibles, decimal coefficient)
    {
        var (wb, refus) = DevisImportEndpoints.Ouvrir(fichier);
        if (wb is null) return refus!;
        using var _ = wb;
        var ws = wb.Worksheets.First();
        var derniereColonne = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        string Titre(int r, int c) => DevisImportEndpoints.Norme(ws.Cell(r, c).GetFormattedString());
        // En-têtes : la première des dix premières lignes qui porte des colonnes d'ancrage ou de gaine (le fichier du client a des titres au-dessus).
        var entete = Enumerable.Range(1, 10).FirstOrDefault(r => Enumerable.Range(1, derniereColonne).Any(c => Systeme().IsMatch(Titre(r, c))));
        if (entete == 0) return DevisEndpoints.Conflit("Colonnes « ANC » et « GAINE » introuvables. Partez de la trame des poutres.");
        int colDalle = 0, colNom = 0, colNiveau = 0, colLongueur = 0, colPoids = 0;
        var colSystemes = new List<(int Col, int Torons, bool Ancrages, string Titre)>();
        var inconnues = new List<string>();
        for (var c = 1; c <= derniereColonne; c++)
        {
            var brut = ws.Cell(entete, c).GetFormattedString().Trim();
            if (brut.Length == 0) continue;
            var t = DevisImportEndpoints.Norme(brut);
            if (t.StartsWith("dalle")) colDalle = c;
            else if (t.StartsWith("poutre")) colNom = c;
            else if (t.StartsWith("niveau")) colNiveau = c;
            else if (t.StartsWith("longueur")) colLongueur = c;
            else if (t.StartsWith("poids") || t.StartsWith("weight")) colPoids = c;
            else if (Systeme().Match(t) is { Success: true } m) colSystemes.Add((c, int.Parse(m.Groups[2].Value), m.Groups[1].Value.StartsWith('a'), brut));
            else if (!(t.StartsWith("ratio") || t.StartsWith("prix") || t.StartsWith("total") || t.StartsWith("montant"))) inconnues.Add(brut);
        }
        if (colNom == 0 && colDalle == 0) colNom = colNiveau;
        if (colNom == 0) return DevisEndpoints.Conflit("Colonne « Poutre » introuvable. Partez de la trame des poutres.");
        if (colPoids == 0) return DevisEndpoints.Conflit("Colonne « Poids » introuvable. Partez de la trame des poutres.");

        var dejaSaisis = SaisiePoutres.Torons(cibles.Select(x => x.Poutres));
        var noms = new HashSet<(string, string)>();
        var parDalle = new Dictionary<Guid, int>();
        var lignes = new List<object>();
        foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > entete))
        {
            var erreurs = new List<string>();
            var vide = true;
            decimal Lire(int col, string titre)
            {
                if (col == 0) return 0;
                var v = DevisImportEndpoints.Nombre(row.Cell(col), out var ko);
                if (ko) erreurs.Add($"{titre} : valeur illisible."); else if (v < 0) erreurs.Add($"{titre} : valeur négative.");
                if (ko || v is not (null or 0)) vide = false;
                // Une valeur démesurée reste hors limites sans déborder dans les calculs.
                return Math.Min(v ?? 0, 1_000_000_000);
            }
            var nom = row.Cell(colNom).GetFormattedString().Trim();
            var longueur = Lire(colLongueur, "Longueur");
            var poids = Lire(colPoids, "Poids");
            var systemes = colSystemes.GroupBy(x => x.Torons).OrderBy(g => g.Key).Select(g =>
            {
                decimal a = 0, gaine = 0;
                foreach (var x in g) { var v = Lire(x.Col, x.Titre); if (x.Ancrages) a = v; else gaine = v; }
                return new SystemeInput(g.Key, a, gaine);
            }).Where(s => s.Ancrages > 0 || s.Gaine > 0).ToList();
            // Ligne préremplie ou de total, sans saisie : ignorée.
            var total = DevisImportEndpoints.Norme(nom) is var n && (n.StartsWith("total") || n.StartsWith("sur total"));
            if (vide && (nom.Length == 0 || total)) continue;

            var reference = colDalle > 0 ? row.Cell(colDalle).GetFormattedString().Trim() : "";
            var dalle = cibles.FirstOrDefault(x => string.Equals(x.Reference, reference, StringComparison.OrdinalIgnoreCase));
            if (colDalle > 0 && dalle is null) erreurs.Add(reference.Length == 0 ? "Dalle manquante." : "Dalle inconnue : aucune dalle ne porte cette référence.");
            if (nom.Length == 0) erreurs.Add("Nom de la poutre manquant.");
            else if (!noms.Add((reference.ToUpperInvariant(), nom.ToUpperInvariant()))) erreurs.Add("Nom en double dans cette dalle.");
            if (poids == 0 && !erreurs.Any(e => e.StartsWith("Poids"))) erreurs.Add("Poids manquant.");
            var saisie = new PoutreInput(nom, longueur, poids, systemes);
            if (erreurs.Count == 0 && SaisiePoutres.Refus([new LigneInput(default, 0, 0, 0, null, Poutres: [saisie])], dejaSaisis) is { } motif) erreurs.Add(motif);
            if (dalle is not null && (parDalle[dalle.Id] = parDalle.GetValueOrDefault(dalle.Id) + 1) == SaisiePoutres.PoutresMax + 1)
                erreurs.Add($"Une dalle porte au plus {SaisiePoutres.PoutresMax} poutres.");
            var lue = erreurs.Count == 0 ? SaisiePoutres.Lire([saisie])[0] : null;
            lignes.Add(new
            {
                ligne = row.RowNumber(), id = dalle?.Id, reference, niveau = dalle?.Emplacement ?? "", nom,
                longueur = lue?.Longueur ?? longueur, poids = lue?.Poids ?? poids,
                systemes = (lue?.Systemes ?? systemes.Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList())
                    .Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
                prix = lue is null ? (decimal?)null : Poutres.Prix(lue.Systemes, lue.Poids, coefficient),
                valide = erreurs.Count == 0, message = string.Join(" ", erreurs),
            });
        }
        return Results.Ok(new { fichier = fichier.FileName, sansDalle = colDalle == 0, colonnesIgnorees = inconnues, lignes });
    }
}
