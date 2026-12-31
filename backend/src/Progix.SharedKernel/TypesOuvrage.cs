namespace Progix.SharedKernel;

/// <summary>
/// Type d'ouvrage d'un projet (décidé le 2026-12-31) : dalles en post-tension, le cas courant, ou poutres en post-tension.
/// Le calcul du prix en dépend. Sans rapport avec le type de construction (immeuble, villa...).
/// </summary>
public static class TypesOuvrage
{
    public const string PostTension = "post_tension";
    public const string PoutrePostTension = "poutre_post_tension";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [PostTension] = "Post-Tension",
        [PoutrePostTension] = "Poutre Post-Tension",
    };
}
