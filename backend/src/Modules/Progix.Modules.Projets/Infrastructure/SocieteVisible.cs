using System.Security.Claims;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Compte limité à une société (décidé le 2026-12-12) : les listes, compteurs et tableaux qui partent des projets
/// (étude, exécution, chantier, logistique, fabrication, interventions, à traiter...) ne montrent que les projets de sa société.
/// Le paramètre « entite » imposé par le contrôle des droits ne suffit pas : ces points d'accès ne le lisent pas.
/// </summary>
public static class SocieteVisible
{
    /// <summary>Projets de la société imposée à la personne ; tous si elle voit les deux sociétés.</summary>
    public static IQueryable<Projet> DeLaSociete(this IQueryable<Projet> projets, ClaimsPrincipal user) =>
        user.EntiteImposee() is { } entite ? projets.Where(p => p.Entite == entite) : projets;
}
