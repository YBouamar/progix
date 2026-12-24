using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projets qui concernent le dessinateur en chef (2026-12-24) : ni bloqués ni supprimés, avec une dalle qui attend ses plans d'exécution, leur envoi au bureau
/// de contrôle ou sa réponse. Filtre de la liste des projets et des avis de messages, jamais une interdiction : un lien ou la recherche ouvrent tout projet.
/// </summary>
public static class PerimetreDessin
{
    /// <summary>Dessinateur en chef et rien d'autre ; une fonction créée suit sa fonction de référence.</summary>
    public static bool Restreint(ClaimsPrincipal user) => user.IsInRole(Roles.DessinateurChef) && !Roles.All.Any(r => r.Code != Roles.DessinateurChef && user.IsInRole(r.Code));

    public static IQueryable<Projet> Projets(ProjetsDbContext db) => db.Projets.AsNoTracking().Where(p => !p.Supprime && !p.Bloque && db.Dalles.Any(d => d.ProjetId == p.Id
        && (d.EtapesFaites == Etapes.ValidationBct - 1
            // Plans à faire : fichiers validés par l'ingénieur, ou plans déjà commencés sans attendre cette validation.
            || (d.EtapesFaites == 0 && (d.FichiersValidesLe != null || db.VersionsPlans.Any(v => v.DalleId == d.Id))))));
}
