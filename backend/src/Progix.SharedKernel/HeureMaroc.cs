namespace Progix.SharedKernel;

/// <summary>
/// Heure légale du Maroc, lue dans la base des fuseaux du système (« Africa/Casablanca ») : GMT+1 jusqu'au 20 septembre 2026, GMT depuis
/// (décret n° 2.26.530), et toute règle à venir. Les dates sont enregistrées en temps universel ; ne jamais ajouter une heure à la main.
/// </summary>
public static class HeureMaroc
{
    private static readonly TimeZoneInfo Fuseau = TimeZoneInfo.FindSystemTimeZoneById("Africa/Casablanca");

    /// <summary>Heure du Maroc d'un instant enregistré en temps universel, pour l'afficher ou en tirer le jour.</summary>
    public static DateTime Locale(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuseau);

    /// <summary>Jour au Maroc d'un instant enregistré en temps universel.</summary>
    public static DateOnly Jour(DateTime utc) => DateOnly.FromDateTime(Locale(utc));

    /// <summary>Premier instant d'un jour au Maroc, en temps universel : borne d'une recherche sur des dates enregistrées.</summary>
    public static DateTime DebutUtc(DateOnly jour) => TimeZoneInfo.ConvertTimeToUtc(jour.ToDateTime(TimeOnly.MinValue), Fuseau);

    /// <summary>Instant d'un jour et d'une heure donnés au Maroc, en temps universel.</summary>
    public static DateTime InstantUtc(DateOnly jour, TimeOnly heure) => TimeZoneInfo.ConvertTimeToUtc(jour.ToDateTime(heure), Fuseau);

    public static DateTime Maintenant => Locale(DateTime.UtcNow);

    public static DateOnly Aujourdhui => Jour(DateTime.UtcNow);
}
