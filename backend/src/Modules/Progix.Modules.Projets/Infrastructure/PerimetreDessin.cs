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
    /// <summary>Dessinateur en chef et rien d'autre : une fonction qui gère aussi les projets garde toute la liste.</summary>
    public static bool Restreint(ClaimsPrincipal user) => user.DirigeLeDessin() && !user.Peut(Droits.ProjetsFiche);

    public static IQueryable<Projet> Projets(ProjetsDbContext db, ClaimsPrincipal user)
    {
        var fonction = user.FindFirstValue(ClaimTypes.Role) ?? "";
        return db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && !p.Bloque && (p.Activite == Activites.PostTension
            ? db.Dalles.Any(d => d.ProjetId == p.Id && (d.EtapesFaites == Etapes.ValidationBct - 1
                // Plans à faire : fichiers validés par l'ingénieur, ou plans déjà commencés sans attendre cette validation.
                || (d.EtapesFaites == 0 && (d.FichiersValidesLe != null || db.VersionsPlans.Any(v => v.DalleId == d.Id)))))
            // Autres activités (propre à la refonte) : une zone dont l'étape en cours revient à la fonction (plans d'exécution à l'origine). Les services relèvent de leur ingénieur.
            : db.Dalles.Any(d => d.ProjetId == p.Id && db.Activites.Any(a => a.Code == p.Activite && !a.Prestation && a.Etapes.Any(e => e.Actif && e.Fonctions.Contains(fonction)
                && !db.EtapesZone.Any(z => z.DalleId == d.Id && z.EtapeActiviteId == e.Id && z.FaitLe != null)
                && !a.Etapes.Any(avant => avant.Actif && avant.Ordre < e.Ordre && !db.EtapesZone.Any(z => z.DalleId == d.Id && z.EtapeActiviteId == avant.Id && z.FaitLe != null)))))));
    }
}
