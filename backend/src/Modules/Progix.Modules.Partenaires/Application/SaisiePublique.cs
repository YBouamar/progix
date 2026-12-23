using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Application;

public sealed record OuverturePublique(string? Jeton = null);
public sealed record EnvoiPublic(string? Jeton = null, InformationsRecues? Informations = null);

/// <summary>
/// Lecture et contrôle de ce qu'envoie le formulaire public (décidé le 2026-12-23) : liste fermée de champs, textes nettoyés, formats et
/// longueurs vérifiés. Tout reste du texte brut : ni HTML ni formule n'est interprété, ici comme à l'affichage.
/// </summary>
public static class SaisiePublique
{
    public const int CorpsMax = 64 * 1024;

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4,
    };

    /// <summary>Null si le corps n'est pas exactement de la forme attendue (champ inconnu, type inattendu, texte invalide).</summary>
    public static T? Lire<T>(byte[] corps) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(corps, Strict); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>Texte d'une ligne : caractères de contrôle, de mise en forme invisible et de sens d'écriture retirés, espaces réduits.</summary>
    public static string? Net(string? s)
    {
        if (s is null) return null;
        var t = new StringBuilder(s.Length);
        foreach (var r in s.EnumerateRunes())
            switch (Rune.GetUnicodeCategory(r))
            {
                case UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.SpaceSeparator: t.Append(' '); break;
                case UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate: break;
                default: t.Append(r.ToString()); break;
            }
        var net = string.Join(' ', t.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Normalize(NormalizationForm.FormC);
        return net.Length == 0 ? null : net;
    }

    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(1);
    private static readonly Regex Courriel = new(@"^[^\s@<>()\[\],;:\\""']{1,64}@[A-Za-z0-9\-]{1,63}(\.[A-Za-z0-9\-]{1,63}){1,5}$", RegexOptions.CultureInvariant, Delai);
    private static readonly Regex Telephone = new(@"^[0-9+().\-/ ]{8,30}$", RegexOptions.CultureInvariant, Delai);
    private static readonly Regex Cin = new(@"^[A-Z0-9]{4,20}$", RegexOptions.CultureInvariant, Delai);

    /// <summary>Informations nettoyées et erreurs par champ, prêtes à afficher. Les champs de l'autre catégorie sont abandonnés.</summary>
    public static (InformationsRecues Infos, Dictionary<string, string[]> Erreurs) Controler(InformationsRecues i)
    {
        var physique = i.Nature == Natures.Physique;
        var morale = i.Nature == Natures.Morale;
        string? SansEspace(string? s) => Net(s)?.Replace(" ", "");
        var n = new InformationsRecues(i.Nature,
            morale ? Net(i.RaisonSociale) : null, morale ? SansEspace(i.Ice) : null, morale ? Net(i.Rc) : null, morale ? Net(i.IdentifiantFiscal) : null, morale ? Net(i.Patente) : null,
            physique ? Net(i.Civilite) : null, physique ? Net(i.NomFamille) : null, physique ? Net(i.Prenom) : null, physique ? SansEspace(i.Cin)?.ToUpperInvariant() : null,
            physique ? Net(i.Nationalite) : null, physique ? i.DateNaissance : null, physique ? Net(i.LieuNaissance) : null,
            Net(i.Adresse), Net(i.Ville), Net(i.Telephone), Net(i.Email), Partenaire(i.BureauEtudes), Partenaire(i.BureauControle), Partenaire(i.Architecte), Partenaire(i.Laboratoire));

        if (!physique && !morale) return (n, new() { ["nature"] = ["Choisissez société ou particulier."] });
        var e = PartenairesEndpoints.Valider(VersFiche(n));
        if (n.Ice is not null && !n.Ice.All(char.IsAsciiDigit)) e["ice"] = ["L'ICE comporte 15 chiffres."];
        if (n.Cin is not null && !Cin.IsMatch(n.Cin)) e["cin"] = ["La CIN ne comporte que des lettres et des chiffres."];
        if (n.Civilite is not (null or "M." or "Mme")) e["civilite"] = ["Choisissez M. ou Mme."];
        if (n.DateNaissance is { } d && (d.Year < 1900 || d > HeureMaroc.Aujourdhui)) e["dateNaissance"] = ["Date de naissance invalide."];
        Coordonnees("", n.Telephone, n.Email);
        foreach (var (cle, _, p) in Partenaires(n))
        {
            if (p.Nom is null) e[$"{cle}.nom"] = ["Indiquez le nom."];
            foreach (var (champ, valeur, max) in new[] { ("nom", p.Nom, 200), ("adresse", p.Adresse, 300), ("telephone", p.Telephone, 30), ("email", p.Email, 200) })
                if (valeur?.Length > max) e.TryAdd($"{cle}.{champ}", [$"{max} caractères au plus."]);
            Coordonnees($"{cle}.", p.Telephone, p.Email);
        }
        return (n, e);

        void Coordonnees(string prefixe, string? telephone, string? email)
        {
            if (telephone is not null && (!Telephone.IsMatch(telephone) || telephone.Count(char.IsAsciiDigit) < 8)) e.TryAdd($"{prefixe}telephone", ["Numéro de téléphone invalide."]);
            if (email is not null && email.Length <= 200 && !Courriel.IsMatch(email)) e[$"{prefixe}email"] = ["Adresse e-mail invalide."];
        }
    }

    private static PartenaireRecu? Partenaire(PartenaireRecu? p)
    {
        if (p is null) return null;
        var n = new PartenaireRecu(Net(p.Nom), Net(p.Adresse), Net(p.Telephone), Net(p.Email));
        return n == new PartenaireRecu() ? null : n;
    }

    /// <summary>Partenaires cités, avec le nom de leur champ et le type de fiche.</summary>
    public static IEnumerable<(string Cle, string Type, PartenaireRecu P)> Partenaires(InformationsRecues i)
    {
        if (i.BureauEtudes is { } be) yield return ("bureauEtudes", TypesPartenaire.Bet, be);
        if (i.BureauControle is { } bc) yield return ("bureauControle", TypesPartenaire.Bct, bc);
        if (i.Architecte is { } a) yield return ("architecte", TypesPartenaire.Architecte, a);
        if (i.Laboratoire is { } l) yield return ("laboratoire", TypesPartenaire.Laboratoire, l);
    }

    /// <summary>Saisie de fiche : type Client final et TVA normale, quoi qu'il arrive.</summary>
    public static PartenaireInput VersFiche(InformationsRecues i) => new(TypesPartenaire.ClientFinal, i.Nature ?? "",
        i.RaisonSociale, i.Ice, i.Rc, i.IdentifiantFiscal, i.Patente, i.Civilite, i.NomFamille, i.Prenom, i.Cin, i.Nationalite, i.DateNaissance, i.LieuNaissance,
        i.Adresse, i.Ville, i.Telephone, i.Email, ExonereTva: false, Contacts: null);
}
