using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Progix.Modules.Partenaires.Domain;

namespace Progix.Modules.Partenaires.Application;

/// <param name="Signalements">Ce que la personne doit contrôler, en clair : champ illisible, valeur lue à un endroit inhabituel.</param>
public sealed record ClientLu(string Nature, string? RaisonSociale = null, string? Ice = null, string? Rc = null,
    string? Civilite = null, string? NomFamille = null, string? Prenom = null, string? Cin = null, string? Nationalite = null,
    DateOnly? DateNaissance = null, string? LieuNaissance = null, string? Adresse = null);

public sealed record PartenaireLu(string Type, string? Nom, string? Adresse, string? Telephone, string? Email, IReadOnlyList<string> Signalements);

public sealed record DocumentLu(string Document, string? Projet, ClientLu Client, IReadOnlyList<PartenaireLu> Partenaires, IReadOnlyList<string> Signalements);

/// <summary>
/// Lecture de la fiche de renseignement et du contrat d'une personne physique, reconnus à leur contenu. Un champ illisible reste vide et se
/// signale : aucune valeur n'est devinée. Renvoie null si le document n'est ni l'un ni l'autre.
/// </summary>
public static class LecteurFicheWord
{
    public const string Fiche = "fiche";
    public const string Contrat = "contrat";

    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(1);
    private static Regex R(string motif) => new(motif, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Delai);

    private static readonly Regex Telephone = R(@"(?:\+|\b00)\d{1,3}(?:[ .\-()]{0,2}\d){8,12}(?!\d)|(?<!\d)0(?:[ .\-]{0,2}\d){9}(?!\d)");
    private static readonly Regex Courriel = R(@"[^\s@<>()\[\],;:""']{1,64}@[a-z0-9\-]{1,63}(?:\.[a-z0-9\-]{1,63}){1,5}");
    private static readonly Regex MarqueTel = R(@"\b(?:tel(?:ephone)?|gsm|portable|fixe|mobile)\b\s*[.:]*\s*");

    public static DocumentLu? Lire(byte[] contenu) => Lire(TexteWord.Lire(contenu));

    public static DocumentLu? Lire(IReadOnlyList<BlocWord> blocs)
    {
        try { return LireFiche(blocs) ?? LireContrat(blocs); }
        catch (RegexMatchTimeoutException) { return null; }
    }

    // Texte comparable de même longueur que l'original : une position trouvée dans l'un vaut dans l'autre.
    internal static string Plier(string s)
    {
        var r = new char[s.Length];
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            r[i] = c switch
            {
                '\u2019' or '\u2018' or '\u02BC' or '`' or '´' => '\'',
                'œ' or 'Œ' => 'o',
                _ when char.IsWhiteSpace(c) => ' ',
                _ when char.IsSurrogate(c) => c,
                _ => char.ToLowerInvariant(c.ToString().Normalize(NormalizationForm.FormD)[0]),
            };
        }
        return new string(r);
    }

    /// <summary>Espaces de toute sorte réduits à un seul, bords nettoyés ; null si rien ne reste.</summary>
    private static string? Net(string? s)
    {
        var t = string.Join(' ', (s ?? "").Split(default(char[]), StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ',', ';', ':');
        return t.Length == 0 ? null : t;
    }

    private static string? Net(IEnumerable<string> lignes) => Net(string.Join(' ', lignes));

    // ----- Fiche de renseignement -----

    private static DocumentLu? LireFiche(IReadOnlyList<BlocWord> blocs)
    {
        var signalements = new List<string>();
        ClientLu? client = null;
        foreach (var t in blocs.Where(b => b.Tableau is not null).Select(b => b.Tableau!))
            if (client is null) client = TableauClient(t, signalements);
        if (client is null) return null;
        var partenaires = blocs.Where(b => b.Tableau is not null).Select(b => TableauPartenaires(b.Tableau!)).FirstOrDefault(p => p is not null) ?? [];
        return new DocumentLu(Fiche, TitreFiche(blocs), client, partenaires, signalements);
    }

    private static ClientLu? TableauClient(IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> t, List<string> signalements)
    {
        for (var l = 0; l < t.Count; l++)
        {
            var titres = t[l].Select(c => Plier(Net(c) ?? "")).ToList();
            int Colonne(Func<string, bool> f) => titres.FindIndex(x => f(x));
            var raison = Colonne(x => x.Contains("raison sociale"));
            var ice = Colonne(x => Regex.IsMatch(x, @"\bice\b", RegexOptions.None, Delai));
            if (raison < 0 || ice < 0 || raison == ice) continue;
            string? Valeur(int c) => c < 0 ? null : Net(t.Skip(l + 1).Where(r => c < r.Count).Select(r => string.Join(' ', r[c])));

            var iceLu = Valeur(ice);
            var iceNet = iceLu is null ? null : Regex.Replace(iceLu, @"(?i)\bice\b|[\s:.\-]", "", RegexOptions.None, Delai);
            if (iceNet is not null && (iceNet.Length != 15 || !iceNet.All(char.IsAsciiDigit)))
            {
                signalements.Add($"ICE illisible : « {Court(iceLu!)} » ne comporte pas 15 chiffres.");
                iceNet = null;
            }
            var client = new ClientLu(Natures.Morale, Valeur(raison), iceNet, Valeur(Colonne(x => x.Contains("registre") || x is "rc" or "n° rc")), Adresse: Valeur(Colonne(x => x.Contains("adresse"))));
            if (client.RaisonSociale is null) signalements.Add("La raison sociale n'est pas renseignée dans le document.");
            if (iceLu is null) signalements.Add("L'ICE n'est pas renseigné dans le document.");
            return client;
        }
        return null;
    }

    private static List<PartenaireLu>? TableauPartenaires(IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> t)
    {
        for (var l = 0; l < t.Count; l++)
        {
            var titres = t[l].Select(c => Plier(Net(c) ?? "")).ToList();
            int adresse = titres.FindIndex(x => x.StartsWith("adresse")), tel = titres.FindIndex(x => x.StartsWith("tel")), mail = titres.FindIndex(x => x.Contains("mail"));
            if (adresse < 0 || tel < 0) continue;

            // Une ligne sans libellé prolonge la précédente.
            var groupes = new List<(string Type, List<string> Nom, List<string> Adresse, List<string> Tel, List<string> Mail)>();
            foreach (var ligne in t.Skip(l + 1).Where(r => r.Count > 0))
            {
                List<string> Cellule(int c) => c < 0 || c >= ligne.Count ? [] : ligne[c].SelectMany(p => p.Split('\n')).Where(x => Net(x) is not null).ToList();
                var premiere = Cellule(0);
                if (Metier(string.Join(' ', premiere)) is { } m) groupes.Add((m, SansLibelle(premiere), Cellule(adresse), Cellule(tel), Cellule(mail)));
                else if (groupes.Count > 0)
                {
                    var g = groupes[^1];
                    g.Nom.AddRange(premiere); g.Adresse.AddRange(Cellule(adresse)); g.Tel.AddRange(Cellule(tel)); g.Mail.AddRange(Cellule(mail));
                }
            }
            if (groupes.Count == 0) continue;
            var lus = new List<PartenaireLu>();
            foreach (var g in groupes)
            {
                var notes = new List<string>();
                var nom = Net(g.Nom);
                var (telephone, resteTel) = ExtraireTelephone(string.Join(' ', g.Tel), notes);
                var (courriel, resteMail) = ExtraireCourriel(string.Join(' ', g.Mail), notes);
                // Nom écrit à la place d'une valeur : pris seulement là où il ne peut pas se confondre avec elle.
                if (nom is null && g.Adresse.Count > 1 && !RessembleAdresse(g.Adresse[0]))
                {
                    nom = Net(g.Adresse[0]); g.Adresse.RemoveAt(0);
                    notes.Add("Nom lu dans la colonne Adresse : à vérifier.");
                }
                else if (nom is null && g.Adresse.Count == 1 && !RessembleAdresse(g.Adresse[0]))
                {
                    nom = Net(g.Adresse[0]); g.Adresse.Clear();
                    notes.Add("Nom lu à la place de l'adresse : à vérifier.");
                }
                else if (nom is null && new[] { resteTel, resteMail }.FirstOrDefault(x => x?.Any(char.IsLetter) == true) is { } reste)
                {
                    nom = reste;
                    notes.Add($"Nom lu dans la colonne {(reste == resteTel ? "Tel" : "Email")} : à vérifier.");
                }
                else
                    foreach (var (x, c) in new[] { (resteTel, "Tel"), (resteMail, "Email") })
                        if (x is not null) notes.Add($"Texte non repris de la colonne {c} : « {Court(x)} ».");
                var adresseLue = Net(g.Adresse);
                if (nom is null && adresseLue is null && telephone is null && courriel is null && notes.Count == 0) continue;
                if (nom is null) notes.Add("Nom non trouvé dans le document.");
                lus.Add(new PartenaireLu(g.Type, nom, adresseLue, telephone, courriel, notes));
            }
            return lus;
        }
        return null;
    }

    private static string? TitreFiche(IReadOnlyList<BlocWord> blocs)
    {
        var lignes = blocs.TakeWhile(b => b.Tableau is null).Select(b => b.Texte ?? "").ToList();
        var debut = lignes.FindIndex(x => Plier(x).Contains("titre du projet"));
        if (debut < 0) return null;
        var p = Plier(lignes[debut]);
        var apres = lignes[debut][(p.IndexOf("titre du projet", StringComparison.Ordinal) + "titre du projet".Length)..];
        var titre = Net(new[] { apres }.Concat(lignes.Skip(debut + 1).TakeWhile(x => !Plier(x).Contains("renseignements"))));
        // Le modèle vierge porte déjà « CONSTRUCTION DE ».
        return titre is null || Plier(titre) is "construction de" or "construction" ? null : titre;
    }

    // ----- Contrat d'une personne physique -----

    private static readonly Regex Personne = R(@"(?<![\p{L}\d'])(?<civ>mr|mme|mlle|m\.|m(?= )|monsieur|madame|mademoiselle)\.?[ ]*(?<nom>[^,;:]{2,160}?)[ ,]*(?=\bde nationalite\b|\bnee? le\b|\bne\(e\) le\b|\bdemeurant\b|\btitulaire\b)");
    private static readonly Regex Nationalite = R(@"\bde nationalite *:? *(?<v>.{2,80}?)[ ,]*(?=\bnee?\b|\bne\(e\)|\bdemeurant\b|\btitulaire\b|$)");
    private static readonly Regex Naissance = R(@"\bne(?:e|\(e\))? *le *:? *(?<v>\d{1,2} ?[\-./] ?\d{1,2} ?[\-./] ?\d{4})?");
    private static readonly Regex Lieu = R(@"\bne(?:e|\(e\))? *le\b[^,]{0,40}?(?:\d{4})?[ ,]*\ba *:? +(?<v>.{2,120}?)[ ,]*(?=\bet? *demeurant\b|\bdemeurant\b|\btitulaire\b|$)");
    private static readonly Regex Demeure = R(@"\bdemeurant *(?:a\b|au\b)? *:? *(?<v>.{2,400}?)[ ,]*(?=\bet? *titulaire\b|\btitulaire\b|\bc\.?i\.?n\b|$)");
    private static readonly Regex Cin = R(@"\b(?:c\.?(?:n\.?)?i\.?(?:n\.?)?(?:e\.?)?|carte (?:d'identite )?nationale(?: d'identite)?(?: electronique)?)(?![a-z]) *(?:n *[°ºo.]+|[°º.]+)? *:? *(?<v>[a-z]{1,3} ?\d{3,8})(?![\da-z])");

    private static DocumentLu? LireContrat(IReadOnlyList<BlocWord> blocs)
    {
        var lignes = blocs.Where(b => b.Texte is not null).SelectMany(b => b.Texte!.Split('\n')).ToList();
        var signalements = new List<string>();
        if (BlocClient(lignes) is not { } bloc) return null;
        var client = LirePersonne(bloc, signalements);
        return client is null ? null : new DocumentLu(Contrat, TitreContrat(lignes), client, MaitriseDoeuvre(lignes), signalements);
    }

    /// <summary>
    /// Présentation du client : chaque partie se termine par « Ci-après dénommé... ». Celle du fournisseur est écartée d'office, même si une
    /// personne physique y représente la société.
    /// </summary>
    private static string? BlocClient(List<string> lignes)
    {
        var partie = new List<string>();
        foreach (var ligne in lignes)
        {
            var p = Plier(ligne).Trim();
            if (p.StartsWith("il a ete convenu") || p.StartsWith("article")) break;
            if (p.StartsWith("ci-apres") || p.StartsWith("ci apres") || p.Contains("ci-apres denomme"))
            {
                partie.Add(ligne);
                var bloc = Net(partie)!;
                partie.Clear();
                if (!Plier(bloc).Contains("fournisseur") && Presente(bloc)) return bloc;
            }
            else if (p is "et :" or "et:" or "et" or "entre :" or "entre:" or "entre") partie.Clear();
            else partie.Add(ligne);
        }
        var reste = Net(partie);
        return reste is not null && !Plier(reste).Contains("fournisseur") && Presente(reste) ? reste : null;
    }

    private static bool Presente(string bloc)
    {
        var p = Plier(bloc);
        return Personne.IsMatch(p) && (p.Contains("nationalite") || p.Contains("demeurant") || p.Contains("titulaire"));
    }

    private static ClientLu? LirePersonne(string bloc, List<string> signalements)
    {
        var p = Plier(bloc);
        string? Prendre(Regex r, string libelle)
        {
            var g = r.Match(p).Groups["v"];
            var v = g.Success ? Net(bloc.Substring(g.Index, g.Length)) : null;
            if (v is null) signalements.Add($"{libelle} : non trouvé dans le document.");
            return v;
        }
        var m = Personne.Match(p);
        var complet = Net(bloc.Substring(m.Groups["nom"].Index, m.Groups["nom"].Length));
        var civilite = m.Groups["civ"].Value.StartsWith("mme") || m.Groups["civ"].Value.StartsWith("mlle") || m.Groups["civ"].Value.StartsWith("ma") ? "Mme" : "M.";
        string? prenom = null, nom = complet;
        if (complet?.IndexOf(' ') is > 0 and var i) { prenom = complet[..i]; nom = complet[(i + 1)..]; }
        signalements.Add(prenom is null ? "Prénom et nom : un seul mot trouvé, à compléter."
            : $"Prénom et nom : « {Court(complet!)} » a été découpé d'office, l'ordre est à vérifier.");

        var nationalite = Prendre(Nationalite, "Nationalité");
        var dateLue = Prendre(Naissance, "Date de naissance");
        DateOnly? naissance = null;
        if (dateLue is not null)
        {
            if (DateOnly.TryParseExact(Regex.Replace(dateLue.Replace(" ", ""), "[-./]", "/", RegexOptions.None, Delai), "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                && d.Year >= 1900 && d <= SharedKernel.HeureMaroc.Aujourdhui) naissance = d;
            else signalements.Add($"Date de naissance illisible : « {dateLue} ».");
        }
        var lieu = Prendre(Lieu, "Lieu de naissance");
        var adresse = Prendre(Demeure, "Adresse");
        var cin = Prendre(Cin, "CIN")?.Replace(" ", "").ToUpperInvariant();
        return new ClientLu(Natures.Physique, Civilite: civilite, NomFamille: nom, Prenom: prenom, Cin: cin, Nationalite: nationalite,
            DateNaissance: naissance, LieuNaissance: lieu, Adresse: adresse);
    }

    private static List<PartenaireLu> MaitriseDoeuvre(List<string> lignes)
    {
        var debut = lignes.FindIndex(x => Regex.IsMatch(Plier(x), @"maitrise d'? ?o?euvre\b.*compose", RegexOptions.None, Delai) || Regex.IsMatch(Plier(x), @"maitrise d'? ?ouvre\b.*compose", RegexOptions.None, Delai));
        var lus = new List<PartenaireLu>();
        if (debut < 0) return lus;
        string? type = null;
        var textes = new List<string>();
        void Clore()
        {
            if (type is null) return;
            var notes = new List<string>();
            var noms = new List<string>();
            string? tel = null, mail = null, adresse = null;
            foreach (var ligne in textes)
            {
                var x = ligne;
                if (Courriel.Match(x) is { Success: true } c) { mail ??= c.Value.TrimEnd('.', '-'); x = x.Remove(c.Index, c.Length); x = Regex.Replace(x, @"(?i)\be-?mail\b\s*:?", "", RegexOptions.None, Delai); }
                if (Telephone.IsMatch(x) || MarqueTel.IsMatch(Plier(x)))
                {
                    var (t, reste) = ExtraireTelephone(x, notes);
                    if (tel is null && t is not null) tel = t; else if (t is not null) notes.Add($"Second numéro non repris : {t}.");
                    x = reste ?? "";
                }
                if (Net(x) is not { } net) continue;
                if (Plier(net).StartsWith("adresse")) adresse = Net(net["adresse".Length..]); else noms.Add(net);
            }
            var nom = Net(noms);
            if (nom is not null || tel is not null || mail is not null || adresse is not null)
            {
                if (nom is null) notes.Add("Nom non trouvé dans le document.");
                lus.Add(new PartenaireLu(type, nom, adresse, tel, mail, notes));
            }
            textes.Clear();
        }
        foreach (var ligne in lignes.Skip(debut + 1).TakeWhile(x => !Plier(x).TrimStart().StartsWith("article")))
        {
            if (Net(ligne) is not { } net) continue;
            // Un libellé ouvre un partenaire ; un même métier déjà ouvert (« Architecte associé ») fait partie de son nom.
            if (Metier(net, enTete: true) is { } m) { Clore(); type = m; textes.AddRange(SansLibelle([net])); }
            else textes.Add(net);
        }
        Clore();
        return lus;
    }

    private static string? TitreContrat(List<string> lignes)
    {
        var i = lignes.FindIndex(x => Plier(x).Contains("objet du contrat"));
        if (i < 0) return null;
        var texte = string.Join(' ', lignes.Skip(i + 1).TakeWhile(x => !Plier(x).TrimStart().StartsWith("article")));
        var g = Regex.Match(texte, "[«“\"](?<v>[^«»“”\"]{3,300})[»”\"]", RegexOptions.None, Delai).Groups["v"];
        return g.Success ? Net(g.Value) : null;
    }

    // ----- Partenaires : libellés, téléphones, courriels -----

    private static readonly (string Type, Regex Libelle)[] Metiers =
    [
        (TypesPartenaire.Bct, R(@"\bbureau +de +controle\b(?: +technique)?(?: *:)? *(?:\(? *\bbct\b *\)?(?= *$))?")),
        (TypesPartenaire.Bet, R(@"\bbureau +d' *etudes?\b(?: +techniques?)?(?: *:)? *(?:\(? *\bbet\b *\)?(?= *$))?")),
        (TypesPartenaire.Architecte, R(@"\barchitecte\b")),
        (TypesPartenaire.Laboratoire, R(@"\blaboratoire\b")),
    ];

    private static string? Metier(string texte, bool enTete = false)
    {
        var p = Plier(texte).TrimStart();
        foreach (var (type, r) in Metiers)
            if (r.Match(p) is { Success: true } m && (!enTete || m.Index == 0)) return type;
        return null;
    }

    /// <summary>Lignes sans le premier libellé de métier, vides retirées.</summary>
    private static List<string> SansLibelle(List<string> lignes)
    {
        // Un libellé peut être coupé sur deux lignes : le texte est réuni avant de le chercher.
        var tout = string.Join(' ', lignes);
        var p = Plier(tout);
        foreach (var (_, r) in Metiers)
            if (r.Match(p) is { Success: true } m) { tout = tout.Remove(m.Index, m.Length); break; }
        return Net(tout) is { } reste ? [reste] : [];
    }

    private static (string? Telephone, string? Reste) ExtraireTelephone(string texte, List<string> notes)
    {
        var numeros = Telephone.Matches(texte);
        string? tel = numeros.Count > 0 ? Net(numeros[0].Value) : null;
        if (tel?.Length > 30) tel = null;
        foreach (Match autre in numeros.Skip(1)) notes.Add($"Second numéro non repris : {Net(autre.Value)}.");
        var reste = Telephone.Replace(texte, " ");
        for (var p = Plier(reste); MarqueTel.Match(p) is { Success: true, Length: > 0 } m; p = Plier(reste)) reste = reste.Remove(m.Index, m.Length);
        return (tel, SansPonctuation(reste));
    }

    private static (string? Courriel, string? Reste) ExtraireCourriel(string texte, List<string> notes)
    {
        var adresses = Courriel.Matches(texte);
        foreach (Match autre in adresses.Skip(1)) notes.Add($"Second e-mail non repris : {autre.Value}.");
        return (adresses.Count > 0 ? adresses[0].Value.TrimEnd('.', '-') : null, SansPonctuation(Courriel.Replace(texte, " ")));
    }

    private static string? SansPonctuation(string s) => s.Any(char.IsLetterOrDigit) ? Net(s)?.Trim('/', '-', '.', ' ') : null;

    /// <summary>Un chiffre ou un mot de voirie : la ligne est une adresse, pas un nom.</summary>
    private static bool RessembleAdresse(string s) =>
        s.Any(char.IsDigit) || Regex.IsMatch(Plier(s), @"\b(rue|av|avenue|bd|boulevard|route|lot|lotissement|imm|immeuble|residence|res|quartier|hay|villa|angle|place|appt?|etage|km|zone|bp)\b", RegexOptions.None, Delai);

    private static string Court(string s) => s.Length <= 80 ? s : s[..80] + "...";
}
