namespace Progix.SharedKernel;

/// <summary>
/// Paramètres des filtres des pages de liste (décidé le 2026-12-17). Les clés suivent la barre de filtres de l'écran :
/// texte « contient », choix multiple séparé par des virgules, dates `xxxDu` / `xxxAu`, nombres `xxxMin` / `xxxMax`, « oui » ou « non ».
/// </summary>
public static class FiltresListe
{
    /// <summary>Valeurs d'un choix multiple (« a,b,c »), sans les vides.</summary>
    public static string[] Valeurs(string? csv) =>
        string.IsNullOrWhiteSpace(csv) ? [] : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Motif ILIKE « contient » d'une saisie.</summary>
    public static string Contient(string texte) => $"%{texte.Trim()}%";

    /// <summary>« oui » vrai, « non » faux, autre chose : pas de filtre.</summary>
    public static bool? OuiNon(string? v) => v == "oui" ? true : v == "non" ? false : null;
}
