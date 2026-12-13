using System.Security.Claims;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Masquage des téléphones et courriels des clients, prospects, contacts, prescripteurs et décideurs, côté serveur : sans le droit
/// <see cref="Droits.ComCoordonnees"/>, la valeur part à nul et la réponse porte « coordonneesMasquees: true ». Une coordonnée vide peut être
/// complétée par qui ne la voit pas, mais une coordonnée existante ne se lit ni ne se remplace (règle d'Accroch').
/// </summary>
public static class Masquage
{
    public static string? Coordonnee(ClaimsPrincipal u, string? valeur) => Perimetre.VoitCoordonnees(u) ? valeur : null;

    /// <summary>Vrai si une valeur existante est cachée à la personne (pour afficher « masqué » plutôt que « vide »).</summary>
    public static bool EstMasquee(ClaimsPrincipal u, string? valeur) => !Perimetre.VoitCoordonnees(u) && !string.IsNullOrWhiteSpace(valeur);

    /// <summary>Valeur à enregistrer : la nouvelle si la personne voit les coordonnées ou si l'ancienne était vide, sinon l'ancienne.</summary>
    public static string? AEnregistrer(ClaimsPrincipal u, string? ancienne, string? nouvelle) =>
        Perimetre.VoitCoordonnees(u) || string.IsNullOrWhiteSpace(ancienne) ? nouvelle : ancienne;

    public static ContactPartenaire Contact(ClaimsPrincipal u, ContactPartenaire c) =>
        c with { Telephone = Coordonnee(u, c.Telephone), Email = Coordonnee(u, c.Email) };
}
