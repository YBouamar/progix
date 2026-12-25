namespace Progix.SharedKernel;

/// <summary>
/// Nom d'une dalle dans les messages et les avis (décidé le 2026-12-25) : son niveau d'abord, le bloc et l'immeuble à côté, sa référence ensuite.
/// Même règle que le composant NomDalle de l'écran. Les documents imprimés et les exports gardent leur présentation.
/// </summary>
public static class NomDalle
{
    private const string Separateur = " · ";

    /// <summary>Emplacement composé (bloc, immeuble, niveau) : le niveau en est toujours la dernière partie.</summary>
    public static string Emplacement(string? bloc, string? immeuble, string niveau) =>
        string.Join(Separateur, new[] { bloc, immeuble, niveau }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>« A · 1er étage » devient « 1er étage · A ».</summary>
    public static string NiveauDAbord(string? emplacement)
    {
        var e = (emplacement ?? "").Trim();
        var i = e.LastIndexOf(Separateur, StringComparison.Ordinal);
        return i < 0 ? e : $"{e[(i + Separateur.Length)..]}{Separateur}{e[..i]}";
    }

    /// <summary>Dans une phrase : « 1er étage · A (APT-2026-00001-01A) » ; sans emplacement, la référence seule.</summary>
    public static string Citer(string reference, string? emplacement) =>
        NiveauDAbord(emplacement) is { Length: > 0 } n ? $"{n} ({reference})" : reference;

    /// <summary>Titre d'un avis : niveau, projet, référence.</summary>
    public static string Titre(string reference, string? emplacement, string projet) =>
        string.Join(Separateur, new[] { NiveauDAbord(emplacement), projet, reference }.Where(x => !string.IsNullOrWhiteSpace(x)));
}
