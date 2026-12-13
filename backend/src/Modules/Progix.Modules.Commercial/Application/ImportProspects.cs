using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Lecture d'un fichier de prospects (lot 5), reprise d'Accroch' : export de l'application salon ou tout fichier Excel (.xlsx) ou CSV.
/// Un titre peut précéder l'en-tête : l'en-tête est la première ligne qui porte au moins deux colonnes reconnues, dans n'importe quel ordre
/// (Société, Contact ou Nom, Fonction, Téléphone ou GSM ou WhatsApp, Email, Ville, Produits, Commercial, Référence, Commentaire).
/// Une colonne reconnue deux fois est mise bout à bout. Les lignes sans société ni contact sont ignorées.
/// </summary>
public static class ImportProspects
{
    public const long TailleMax = 5 * 1024 * 1024;
    public const int LignesMax = 2000;

    /// <summary>Champs reconnus dans un fichier de prospects.</summary>
    public static class Champs
    {
        public const string RaisonSociale = "raisonSociale", ContactNom = "contactNom", ContactFonction = "contactFonction", Telephone = "telephone",
            Email = "email", Ville = "ville", Produits = "produits", Commercial = "commercial", Reference = "reference", Commentaire = "commentaire";
    }

    /// <summary>Libellé de chaque champ, dans l'ordre de la trame.</summary>
    public static readonly (string Champ, string Libelle)[] Libelles =
    [
        (Champs.RaisonSociale, "Société"), (Champs.ContactNom, "Contact"), (Champs.ContactFonction, "Fonction"), (Champs.Telephone, "Téléphone"),
        (Champs.Email, "Email"), (Champs.Ville, "Ville"), (Champs.Produits, "Produits"), (Champs.Commercial, "Commercial"),
        (Champs.Reference, "Référence"), (Champs.Commentaire, "Commentaire"),
    ];

    /// <summary>En-têtes reconnus, déjà normalisés (repris d'Accroch').</summary>
    private static readonly Dictionary<string, string[]> Synonymes = new()
    {
        [Champs.RaisonSociale] = ["societe", "raison sociale", "entreprise", "nom societe", "company", "client", "prospect", "denomination"],
        [Champs.ContactNom] = ["contact", "nom", "nom contact", "nom complet", "prenom nom", "nom et prenom", "visiteur", "interlocuteur"],
        [Champs.ContactFonction] = ["fonction", "poste", "titre"],
        [Champs.Telephone] = ["telephone", "tel", "gsm", "mobile", "portable", "whatsapp", "numero", "telephone whatsapp"],
        [Champs.Email] = ["email", "e mail", "mail", "adresse email", "courriel"],
        [Champs.Ville] = ["ville", "city", "localite", "zone"],
        [Champs.Produits] = ["produits", "produit", "prestations", "prestation", "interets", "interet", "produits interesses", "besoins"],
        [Champs.Commercial] = ["commercial", "tc", "saisi par", "commercial email", "vendeur", "agent"],
        [Champs.Reference] = ["id", "reference", "ref", "identifiant"],
        [Champs.Commentaire] = ["commentaire", "commentaires", "remarque", "notes", "note", "observations"],
    };

    /// <summary>Mots qui désignent un produit d'intérêt (codes de la liste « produit » posée au lot 0), repris d'Accroch'.</summary>
    private static readonly (Regex Motif, string Code)[] MotsProduits =
    [
        (new(@"post.?tension|\bpt\b"), "post_tension"), (new("poutrelle"), "poutrelles"), (new("hourdi"), "hourdis"), (new(@"\bdab\b|dalle alveol"), "dab"),
        (new(@"\bpp\b|poutre"), "pp"), (new("eps|polystyr"), "blocs_eps"), (new("reticul|cassetton"), "reticule_cassettones"), (new("delta"), "delta"),
        (new("poteau"), "poteaux"), (new(@"\bpts\b"), "pts"), (new("agglo"), "agglos"), (new("bordure"), "bordures"), (new("pave"), "paves"),
    ];

    /// <summary>Erreur de lecture, avec un message prêt à afficher.</summary>
    public sealed class ErreurImport(string message) : Exception(message);

    /// <summary>Ligne lue : numéro de ligne dans le fichier (1 pour la première) et valeurs par champ.</summary>
    public sealed record LigneLue(int Numero, IReadOnlyDictionary<string, string> Valeurs)
    {
        public string? this[string champ] => Valeurs.TryGetValue(champ, out var v) ? v : null;
        /// <summary>Raison sociale du prospect : la société, sinon le nom du contact (un particulier).</summary>
        public string RaisonSociale => (this[Champs.RaisonSociale] ?? this[Champs.ContactNom] ?? "").Trim();
        /// <summary>Contact : seulement quand une société est indiquée (sinon le nom est la raison sociale).</summary>
        public string? Contact => this[Champs.RaisonSociale] is null ? null : this[Champs.ContactNom];
    }

    public sealed record Lecture(IReadOnlyList<LigneLue> Lignes, IReadOnlyList<string> Colonnes);

    /// <summary>Texte comparable : sans accents, en minuscules, la ponctuation remplacée par des espaces.</summary>
    public static string Normaliser(string? s)
    {
        var d = (s ?? "").Normalize(NormalizationForm.FormD);
        var sans = new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
        return string.Join(' ', new string(sans.Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static string? ChampPour(string? entete)
    {
        var n = Normaliser(entete);
        if (n.Length == 0) return null;
        foreach (var (champ, liste) in Synonymes) if (liste.Contains(n)) return champ;
        return null;
    }

    /// <summary>Lit le fichier (.xlsx, .csv ou .txt) et rend les lignes sous l'en-tête reconnu.</summary>
    public static Lecture Lire(byte[] contenu, string nomFichier) => Lire(Tableau(contenu, nomFichier));

    public static Lecture Lire(IReadOnlyList<string[]> tableau)
    {
        var indexEntete = -1;
        for (var i = 0; i < tableau.Count && indexEntete < 0; i++)
            if (tableau[i].Count(c => ChampPour(c) is not null) >= 2) indexEntete = i;
        if (indexEntete < 0) throw new ErreurImport("Aucune ligne d'en-tête reconnue (attendu par exemple : Société, Contact, Téléphone, Ville).");
        var colonnes = tableau[indexEntete].Select(ChampPour).ToArray();
        var lignes = new List<LigneLue>();
        for (var i = indexEntete + 1; i < tableau.Count; i++)
        {
            var valeurs = new Dictionary<string, string>();
            for (var c = 0; c < colonnes.Length; c++)
            {
                if (colonnes[c] is not { } champ) continue;
                var v = (c < tableau[i].Length ? tableau[i][c] : "").Trim();
                if (v.Length == 0) continue;
                valeurs[champ] = valeurs.TryGetValue(champ, out var deja) ? $"{deja} {v}" : v;
            }
            if (valeurs.ContainsKey(Champs.RaisonSociale) || valeurs.ContainsKey(Champs.ContactNom)) lignes.Add(new LigneLue(i + 1, valeurs));
        }
        return new Lecture(lignes, colonnes.OfType<string>().Distinct().ToList());
    }

    /// <summary>Cellules brutes du fichier, une ligne par tableau.</summary>
    public static IReadOnlyList<string[]> Tableau(byte[] contenu, string nomFichier)
    {
        var nom = nomFichier.ToLowerInvariant();
        if (nom.EndsWith(".csv") || nom.EndsWith(".txt"))
        {
            var texte = LireTexte(contenu);
            return ParserCsv(texte);
        }
        if (!nom.EndsWith(".xlsx")) throw new ErreurImport("Format non pris en charge : utilisez un fichier .xlsx ou .csv.");
        try
        {
            using var flux = new MemoryStream(contenu);
            using var wb = new XLWorkbook(flux);
            var ws = wb.Worksheets.FirstOrDefault();
            if (ws is null) return [];
            var derniereColonne = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
            var derniereLigne = ws.LastRowUsed()?.RowNumber() ?? 0;
            var lignes = new List<string[]>();
            for (var r = 1; r <= derniereLigne; r++)
                lignes.Add(Enumerable.Range(1, derniereColonne).Select(c => Texte(ws.Cell(r, c))).ToArray());
            return lignes;
        }
        catch (ErreurImport) { throw; }
        catch (Exception) { throw new ErreurImport("Le fichier n'a pas pu être lu : vérifiez qu'il s'agit d'un classeur Excel (.xlsx)."); }
    }

    /// <summary>Texte UTF-8 (marque d'ordre retirée) ; un fichier qui n'est pas en UTF-8 valide est lu en Windows-1252, cas d'un CSV enregistré par Excel.</summary>
    private static string LireTexte(byte[] contenu)
    {
        try { return new UTF8Encoding(false, true).GetString(contenu).TrimStart('﻿'); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(contenu); }
    }

    /// <summary>Valeur d'une cellule en texte ; un nombre (téléphone saisi sans format texte) est écrit sans décimales ni exposant.</summary>
    private static string Texte(IXLCell c) => c.DataType switch
    {
        XLDataType.Blank => "",
        XLDataType.Number => c.GetDouble().ToString("0.##########", CultureInfo.InvariantCulture),
        XLDataType.Boolean => c.GetBoolean() ? "oui" : "non",
        XLDataType.DateTime => c.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        _ => c.GetString(),
    };

    /// <summary>CSV : séparateur « ; » ou « , » (le plus fréquent de la première ligne), guillemets doublés, retours à la ligne dans une cellule.</summary>
    public static IReadOnlyList<string[]> ParserCsv(string texte)
    {
        var premiere = texte.Split('\n', 2)[0];
        var sep = premiere.Count(c => c == ';') >= premiere.Count(c => c == ',') ? ';' : ',';
        var lignes = new List<string[]>();
        var ligne = new List<string>();
        var cellule = new StringBuilder();
        var guillemets = false;
        for (var i = 0; i < texte.Length; i++)
        {
            var c = texte[i];
            if (guillemets)
            {
                if (c == '"' && i + 1 < texte.Length && texte[i + 1] == '"') { cellule.Append('"'); i++; }
                else if (c == '"') guillemets = false;
                else cellule.Append(c);
            }
            else if (c == '"') guillemets = true;
            else if (c == sep) { ligne.Add(cellule.ToString()); cellule.Clear(); }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texte.Length && texte[i + 1] == '\n') i++;
                ligne.Add(cellule.ToString()); cellule.Clear();
                lignes.Add([.. ligne]); ligne.Clear();
            }
            else cellule.Append(c);
        }
        if (cellule.Length > 0 || ligne.Count > 0) { ligne.Add(cellule.ToString()); lignes.Add([.. ligne]); }
        return lignes;
    }

    /// <summary>
    /// Produits d'intérêt reconnus dans un texte libre : mots d'Accroch' (post-tension, poutrelles, hourdis...) et libellés de la liste réglable,
    /// limités aux codes connus de la liste.
    /// </summary>
    public static List<string> Produits(string? texte, IReadOnlyCollection<(string Code, string Libelle)> liste)
    {
        if (string.IsNullOrWhiteSpace(texte)) return [];
        var n = $" {Normaliser(texte)} ";
        var codes = liste.Select(l => l.Code).ToHashSet();
        var trouves = MotsProduits.Where(m => codes.Contains(m.Code) && m.Motif.IsMatch(n)).Select(m => m.Code).ToList();
        foreach (var (code, libelle) in liste)
        {
            var l = Normaliser(libelle);
            if (l.Length >= 3 && n.Contains($" {l} ")) trouves.Add(code);
        }
        return trouves.Distinct().ToList();
    }

    /// <summary>Adresse électronique gardée seulement si elle a la forme x@y.z (règle d'Accroch').</summary>
    public static string? Email(string? s) => s is not null && Regex.IsMatch(s.Trim(), @"^\S+@\S+\.\S+$") ? s.Trim() : null;

    /// <summary>
    /// Commercial d'une ligne : indiqué par son nom (« prénom nom » ou « nom prénom ») ou par une adresse dont la partie avant @ reprend
    /// le nom (prenom.nom@...). Null si personne ne correspond.
    /// </summary>
    public static T? Commercial<T>(string? valeur, IEnumerable<T> commerciaux, Func<T, string> nom) where T : class
    {
        if (string.IsNullOrWhiteSpace(valeur)) return null;
        var v = valeur.Contains('@') ? valeur.Split('@')[0] : valeur;
        var cle = Normaliser(v);
        if (cle.Length == 0) return null;
        foreach (var c in commerciaux)
        {
            var mots = Normaliser(nom(c)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (mots.Length == 0) continue;
            if (string.Join(' ', mots) == cle || string.Join(' ', mots.Reverse()) == cle) return c;
        }
        return null;
    }

    /// <summary>Décision prise pour une ligne avant tout contrôle parmi les partenaires.</summary>
    public enum Constat { ACreer, DejaFiche, EnDoubleDansLeFichier, SansNom }

    /// <summary>
    /// Doublons parmi les fiches commerciales (nom normalisé) et à l'intérieur du fichier : seule la première ligne d'un même nom est retenue.
    /// </summary>
    public static IReadOnlyList<Constat> Constater(IReadOnlyList<LigneLue> lignes, ISet<string> clesExistantes)
    {
        var vues = new HashSet<string>();
        return lignes.Select(l =>
        {
            var cle = Fiches.Cle(l.RaisonSociale);
            if (cle.Length == 0) return Constat.SansNom;
            if (clesExistantes.Contains(cle)) return Constat.DejaFiche;
            return vues.Add(cle) ? Constat.ACreer : Constat.EnDoubleDansLeFichier;
        }).ToList();
    }

    /// <summary>Trame vierge : en-têtes reconnus, deux lignes d'exemple et un onglet d'aide.</summary>
    public static byte[] Trame(IEnumerable<string> sources)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Prospects");
        for (var c = 0; c < Libelles.Length; c++) ws.Cell(1, c + 1).Value = Libelles[c].Libelle;
        ws.Column(4).Style.NumberFormat.Format = "@";
        var entete = ws.Range(1, 1, 1, Libelles.Length);
        entete.Style.Font.Bold = true; entete.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B2A6B"); entete.Style.Font.FontColor = XLColor.White;
        string[][] exemples =
        [
            ["Immobilière Exemple SARL", "Karim Exemple", "Gérant", "0661000000", "k.exemple@exemple.ma", "Casablanca", "Post-tension, hourdis", "", "S-001", "Projet R+4 à Bouskoura"],
            ["", "Youssef Bennani", "", "0662000000", "", "Rabat", "Poutrelles", "", "S-002", "Villa individuelle"],
        ];
        for (var r = 0; r < exemples.Length; r++)
            for (var c = 0; c < Libelles.Length; c++) ws.Cell(r + 2, c + 1).SetValue(exemples[r][c]);
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);

        var aide = wb.AddWorksheet("Aide");
        string[] lignes =
        [
            "Une ligne par prospect, dans le premier onglet. Les colonnes peuvent être dans n'importe quel ordre ; un titre peut précéder la ligne d'en-tête.",
            "Société : raison sociale. Laissée vide pour un particulier : le nom du contact devient alors le nom du prospect.",
            "Noms de colonnes acceptés : Société (ou Entreprise, Raison sociale), Contact (ou Nom, Nom complet), Fonction, Téléphone (ou GSM, WhatsApp), Email, Ville, Produits (ou Prestations), Commercial (ou Saisi par), Référence (ou ID), Commentaire.",
            "Produits : texte libre (« post-tension, hourdis... ») ; les produits reconnus sont rattachés au prospect.",
            "Commercial : prénom et nom du technico-commercial, ou son adresse prenom.nom@... Pris en compte seulement pour qui affecte les prospects ; sinon le commercial par défaut choisi à l'import.",
            "Commentaire : versé comme note dans la chronologie du prospect.",
            "Un prospect déjà présent (même nom, sans accents, casse ni ponctuation), ou déjà client ou partenaire de PROGIX, n'est pas recréé : la ligne est listée.",
            $"Sources possibles (choisies à l'import) : {string.Join(", ", sources)}.",
            "Fichier .xlsx ou .csv (séparateur ; ou ,), 5 Mo au plus.",
        ];
        for (var i = 0; i < lignes.Length; i++) aide.Cell(i + 1, 1).SetValue(lignes[i]);
        aide.Column(1).Width = 140;
        using var sortie = new MemoryStream();
        wb.SaveAs(sortie);
        return sortie.ToArray();
    }
}
