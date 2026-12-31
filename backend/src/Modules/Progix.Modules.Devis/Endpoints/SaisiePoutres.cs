using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

/// <param name="Lue">Valeurs du fichier lu pour la poutre, renvoyées telles quelles par l'écran ; absentes : saisie seule.</param>
public record PoutreInput(string? Nom, decimal Longueur, decimal Poids, List<SystemeInput>? Systemes, PoutreLueInput? Lue = null);
public record PoutreLueInput(string? Fichier, decimal Poids, List<SystemeInput>? Systemes);

/// <summary>
/// Saisie des poutres, commune au devis et à la pré-exécution. La grille, un fichier PTTotal ou une autre source donnent la même forme
/// (<see cref="PoutreInput"/>) : le serveur relit les valeurs et recalcule toujours les prix.
/// </summary>
internal static class SaisiePoutres
{
    public const int NomMax = 60;
    private const int PoutresMax = 200;
    private const long TailleMax = 5 * 1024 * 1024;

    /// <summary>Motif de refus des poutres saisies, ou null.</summary>
    /// <param name="dejaSaisis">Types d'ancrage déjà enregistrés, encore acceptés.</param>
    public static string? Refus(IEnumerable<LigneInput> lignes, IReadOnlySet<int> dejaSaisis)
    {
        foreach (var poutres in lignes.Select(l => l.Poutres ?? []))
        {
            if (poutres.Count > PoutresMax) return $"Une dalle porte au plus {PoutresMax} poutres.";
            foreach (var p in poutres)
            {
                if (string.IsNullOrWhiteSpace(p.Nom)) return "Chaque poutre a un nom.";
                if (p.Nom.Trim().Length > NomMax) return $"Le nom d'une poutre compte au plus {NomMax} caractères.";
                if (p.Longueur is < 0 or > 10_000) return $"Poutre {p.Nom.Trim()} : la longueur doit être comprise entre 0 et 10 000 m.";
                if (p.Poids is < 0 or > 1_000_000) return $"Poutre {p.Nom.Trim()} : le poids doit être compris entre 0 et 1 000 000 kg.";
                var systemes = p.Systemes ?? [];
                if (systemes.Any(s => s.Torons is < 1 or > 99 || s.Ancrages is < 0 or > 100_000 || s.Gaine is < 0 or > 1_000_000))
                    return $"Poutre {p.Nom.Trim()} : les ancrages et gaines ne peuvent pas être négatifs ni démesurés.";
                if (systemes.FirstOrDefault(s => (s.Ancrages > 0 || s.Gaine > 0) && !SystemesAncrage.Existe(s.Torons) && !dejaSaisis.Contains(s.Torons)) is { } inconnu)
                    return $"Type d'ancrage S{inconnu.Torons} inconnu : les types existants sont {SystemesAncrage.Liste}.";
            }
        }
        return null;
    }

    public static IReadOnlySet<int> Torons(IEnumerable<IEnumerable<PoutreLigne>> poutres) =>
        poutres.SelectMany(l => l).SelectMany(p => p.Systemes.Select(s => s.Torons)).ToHashSet();

    public static List<PoutreLigne> Lire(IEnumerable<PoutreInput> saisies) => saisies.Select(p => new PoutreLigne
    {
        Nom = p.Nom!.Trim(), Longueur = Math.Round(p.Longueur, 2), Poids = Math.Round(p.Poids, 2), Systemes = Systemes(p.Systemes),
        Lue = p.Lue is { Fichier: { Length: > 0 } f } l
            ? new PoutreLue { Fichier = f.Length > 200 ? f[..200] : f, Poids = Math.Round(l.Poids, 2), Systemes = Systemes(l.Systemes) } : null,
    }).ToList();

    /// <summary>Systèmes saisis : ceux qui ont un ancrage ou une gaine, une fois chacun.</summary>
    private static List<SystemeLigne> Systemes(List<SystemeInput>? saisis) =>
        (saisis ?? []).Where(s => s.Ancrages > 0 || s.Gaine > 0).GroupBy(s => s.Torons).Select(x => x.First()).OrderBy(s => s.Torons)
            .Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = Math.Round(s.Gaine, 2) }).ToList();

    public static object Vue(IEnumerable<PoutreLigne> poutres) => poutres.Select(p => new
    {
        nom = p.Nom, longueur = p.Longueur, poids = p.Poids, prix = p.Prix,
        systemes = p.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
        lue = p.Lue is { } l ? new { fichier = l.Fichier, poids = l.Poids, systemes = l.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }) } : null,
    });

    /// <summary>Contrôle avant envoi du devis ou validation de la pré-exécution : des poutres sur chaque dalle, un poids sur chaque poutre.</summary>
    public static string? RefusComplet(IEnumerable<(string Reference, string Emplacement, IReadOnlyList<PoutreLigne> Poutres)> dalles)
    {
        foreach (var (reference, emplacement, poutres) in dalles)
        {
            if (poutres.Count == 0) return $"La dalle {NomDalle.Citer(reference, emplacement)} n'a aucune poutre.";
            if (poutres.FirstOrDefault(p => p.Poids <= 0) is { } p) return $"La poutre {p.Nom} de la dalle {NomDalle.Citer(reference, emplacement)} n'a pas de poids.";
        }
        return null;
    }

    /// <summary>Lit le PTTotal d'une poutre et garde le fichier avec ses documents. Rien n'est chiffré : l'écran reprend les valeurs.</summary>
    public static async Task<IResult> LirePttotalAsync(IFormFile fichier, string contexte, Guid cibleId, ILecturePoutre lecture, IFichiersContenu depot, ClaimsPrincipal user, CancellationToken ct)
    {
        if (fichier.Length is 0 or > TailleMax) return DevisEndpoints.Conflit("Un export ADAPT pèse au plus 5 Mo.");
        using var tampon = new MemoryStream();
        await fichier.CopyToAsync(tampon, ct);
        var lu = lecture.Lire(System.Text.Encoding.Latin1.GetString(tampon.ToArray()));
        if (lu.Erreur is not null) return DevisEndpoints.Conflit(lu.Erreur);
        var nom = Path.GetFileName(fichier.FileName);
        if (nom.Length > 200) nom = nom[..200];
        tampon.Position = 0;
        await depot.DeposerAsync(contexte, cibleId, null, nom, "application/rtf", tampon, user, ct);
        return Results.Ok(new
        {
            fichier = nom, poids = lu.Poids,
            systemes = lu.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
        });
    }
}
