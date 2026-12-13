using Microsoft.EntityFrameworkCore;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Application;

/// <summary>
/// Règle des doublons d'un client ou partenaire (BUSINESS_RULES 3), seule source pour la fiche (écran), l'import Excel et l'activité commerciale
/// (<see cref="IPartenairesEcriture.DoublonsAsync"/>) : ICE ou CIN identique, bloquant ; même nom sans accents, casse ni ponctuation, ou même
/// téléphone sur ses neuf derniers chiffres, avertissement. Les fiches archivées comptent : on ne recrée pas un partenaire qu'on a rangé.
/// </summary>
public static class DoublonsPartenaires
{
    /// <summary>Un nom plus court ne se compare pas (trop de faux doublons).</summary>
    public const int LongueurNomMin = 3;

    /// <summary>Chiffres du téléphone comparés : les neuf derniers, pour ignorer l'indicatif (+212, 0).</summary>
    public const int ChiffresTelephone = 9;

    /// <summary>Doublons probables renvoyés au plus.</summary>
    public const int ProbablesMax = 5;

    public static string? Net(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>ICE comparable : sans espaces.</summary>
    public static string? IceNet(string? ice) => Net(ice?.Replace(" ", ""));

    /// <summary>CIN comparable : sans espaces, en majuscules (la fiche l'enregistre ainsi).</summary>
    public static string? CinNet(string? cin) => Net(cin?.Replace(" ", ""))?.ToUpperInvariant();

    /// <summary>Nom comparable : minuscules, sans accents, lettres et chiffres seulement.</summary>
    public static string NomNormalise(string? s) => new((s ?? "").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
        .Where(char.IsLetterOrDigit).Where(c => c < 128).ToArray());

    /// <summary>Téléphone comparable : ses neuf derniers chiffres.</summary>
    public static string Chiffres(string? s)
    {
        var c = new string((s ?? "").Where(char.IsAsciiDigit).ToArray());
        return c.Length > ChiffresTelephone ? c[^ChiffresTelephone..] : c;
    }

    /// <summary>
    /// Noms comparables d'une fiche. Personne physique : prénom et nom dans les deux ordres, sans la civilité (l'écran saisit « prénom nom »,
    /// un prospect peut être écrit « nom prénom ») ; autres catégories : la raison sociale.
    /// </summary>
    public static IReadOnlyList<string> ClesNom(string nature, string? raisonSociale, string? prenom, string? nom)
    {
        var cles = nature == Natures.Physique
            ? new[] { NomNormalise($"{prenom} {nom}"), NomNormalise($"{nom} {prenom}") }
            : [NomNormalise(raisonSociale)];
        return cles.Where(c => c.Length >= LongueurNomMin).Distinct().ToList();
    }

    public static IReadOnlyList<string> ClesNom(Partenaire p) => ClesNom(p.Nature, p.RaisonSociale, p.Prenom, p.Nom);

    /// <summary>Doublon probable trouvé, avec ce qui le rapproche.</summary>
    public sealed record Probable(Partenaire Partenaire, bool MemeNom, bool MemeTelephone)
    {
        /// <summary>Motif du contrat : nom ou telephone (le nom l'emporte quand les deux concordent).</summary>
        public string Motif => MemeNom ? "nom" : "telephone";

        /// <summary>Motif affiché par l'écran de la fiche.</summary>
        public string Libelle => MemeNom && MemeTelephone ? "même nom et même téléphone" : MemeNom ? "même nom" : "même téléphone";
    }

    /// <summary>Fiches dont l'ICE ou la CIN est identique (bloquant), hors <paramref name="sauf"/>.</summary>
    public static async Task<List<Partenaire>> BloquantsAsync(PartenairesDbContext db, string? ice, string? cin, Guid? sauf, CancellationToken ct = default)
    {
        ice = IceNet(ice);
        cin = CinNet(cin);
        if (ice is null && cin is null) return [];
        return await db.Partenaires.AsNoTracking()
            .Where(p => p.Id != sauf && ((ice != null && p.Ice == ice) || (cin != null && p.Cin == cin)))
            .OrderBy(p => p.CreatedAt).ToListAsync(ct);
    }

    /// <summary>Fiches au même nom ou au même téléphone (avertissement), hors <paramref name="sauf"/>, <see cref="ProbablesMax"/> au plus.</summary>
    public static async Task<List<Probable>> ProbablesAsync(PartenairesDbContext db, string? nom, string? telephone, Guid? sauf, CancellationToken ct = default)
    {
        var n = NomNormalise(nom);
        var t = Chiffres(telephone);
        var parNom = n.Length >= LongueurNomMin;
        var parTel = t.Length >= ChiffresTelephone;
        if (!parNom && !parTel) return [];
        var tous = await db.Partenaires.AsNoTracking().Where(p => p.Id != sauf).OrderBy(p => p.CreatedAt).ToListAsync(ct);
        return tous
            .Select(p => new Probable(p, parNom && ClesNom(p).Contains(n), parTel && Chiffres(p.Telephone) == t))
            .Where(x => x.MemeNom || x.MemeTelephone)
            .Take(ProbablesMax).ToList();
    }

    /// <summary>Doublons au sens du contrat : bloquants (ICE, CIN), puis probables qui ne sont pas déjà bloquants.</summary>
    public static async Task<DoublonsPartenaire> ChercherAsync(PartenairesDbContext db, string? nom, string? telephone, string? ice, string? cin,
        Guid? sauf = null, CancellationToken ct = default)
    {
        var ic = IceNet(ice);
        var bloquants = (await BloquantsAsync(db, ice, cin, sauf, ct))
            .Select(p => Doublon(p, ic is not null && p.Ice == ic ? "ice" : "cin")).ToList();
        var probables = (await ProbablesAsync(db, nom, telephone, sauf, ct))
            .Where(x => bloquants.All(b => b.Id != x.Partenaire.Id))
            .Select(x => Doublon(x.Partenaire, x.Motif)).ToList();
        return bloquants.Count == 0 && probables.Count == 0 ? DoublonsPartenaire.Aucun : new DoublonsPartenaire(bloquants, probables);
    }

    private static DoublonPartenaire Doublon(Partenaire p, string motif) => new(p.Id, p.NomAffiche, p.Type, p.Ville, motif);
}
