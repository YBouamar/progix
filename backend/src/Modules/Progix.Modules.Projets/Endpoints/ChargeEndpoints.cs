using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;
using C = Progix.Modules.Projets.Domain.ChargeCollaborateurs;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Charge des collaborateurs proposés à une affectation (décidé le 2026-12-14) : pour chaque personne de la qualité voulue,
/// dossiers en cours, remises des 6 derniers mois et délai moyen en jours, triés du moins chargé au plus chargé.
/// Calcul limité aux projets de la société du compte (compte limité à une société) ; projets supprimés exclus.
/// </summary>
public static class ChargeEndpoints
{
    /// <summary>
    /// Accès : ceux qui affectent ce type de collaborateur ; aussi la charge des ingénieurs (consultation) pour les ingénieurs,
    /// et la page Interventions pour les techniciens, hors compte limité à ses affectations.
    /// </summary>
    internal static bool PeutVoir(ClaimsPrincipal u, string type) => type switch
    {
        C.IngenieurDevis or C.Ingenieur or C.Etude => u.Peut(Droits.EtudesAffectation) || u.Peut(Droits.ChargeIngenieurs),
        C.Technicien => u.Peut(Droits.EtudesAffectation) || (InterventionsEndpoints.PeutVoir(u) && !u.SeulementAffectations()),
        C.Dessinateur => u.Peut(Droits.ExecutionAffectation),
        C.ChefChantier => u.Peut(Droits.ChantierAffectation),
        _ => false,
    };

    private static string Qualite(string type) => type switch
    {
        C.Dessinateur => Droits.QualiteDessinateur,
        C.Technicien => Droits.QualiteTechnicien,
        C.ChefChantier => Droits.QualiteChefChantier,
        _ => Droits.QualiteIngenieur,
    };

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/charge/{type}", async (string type, ProjetsDbContext db, IUtilisateursLookup users, IDevisLookup devis, ClaimsPrincipal user) =>
        {
            if (!C.Remises.ContainsKey(type)) return Results.NotFound();
            if (!PeutVoir(user, type)) return Results.Forbid();
            var candidats = (await users.ParQualiteAsync(Qualite(type))).Select(u => (u.Id, u.Nom)).ToList();
            var (periodes, livrables) = await DonneesAsync(type, db, devis, user);
            var charges = C.Trier(C.Calculer(candidats, periodes, livrables, DateOnly.FromDateTime(DateTime.UtcNow)));
            return Results.Ok(new
            {
                type, remise = C.Remises[type], mois = C.MoisHistorique,
                personnes = charges.Select(c => new { userId = c.UserId, nom = c.Nom, enCours = c.EnCours, remises = c.Remises, delaiMoyen = c.DelaiMoyen }),
            });
        }).WithTags("Charge des collaborateurs").RequireAuthorization();
    }

    private static DateOnly Jour(DateTime d) => DateOnly.FromDateTime(d);

    /// <summary>Date à laquelle l'étape <paramref name="numero"/> a été faite, par dalle (dalles où elle est faite).</summary>
    private static async Task<Dictionary<Guid, DateTime>> EtapesFaitesAsync(ProjetsDbContext db, int numero, List<Guid> dalleIds) =>
        (await db.Etapes.AsNoTracking().Where(e => e.Numero == numero && e.FaitLe != null && dalleIds.Contains(e.DalleId)).Select(e => new { e.DalleId, e.FaitLe }).ToListAsync())
            .GroupBy(e => e.DalleId).ToDictionary(g => g.Key, g => g.Max(e => e.FaitLe!.Value));

    /// <summary>Affectations et livrables du type, sur les projets visibles par la personne.</summary>
    internal static async Task<(List<C.Periode>, List<C.Livrable>)> DonneesAsync(string type, ProjetsDbContext db, IDevisLookup devis, ClaimsPrincipal user)
    {
        var projets = await db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime).Select(p => new { p.Id, p.Activite }).ToListAsync();
        var activiteDe = projets.ToDictionary(p => p.Id, p => p.Activite);
        var ids = projets.Select(p => p.Id).ToList();
        var postTension = projets.Where(p => p.Activite == Activites.PostTension).Select(p => p.Id).ToList();

        // Affectations par projet : les deux rôles d'ingénieur, les techniciens et les chefs de chantier.
        async Task<List<C.Periode>> ParProjet(string fonction) =>
            (await db.Affectations.AsNoTracking().Where(a => a.Fonction == fonction && ids.Contains(a.ProjetId)).ToListAsync())
                .Select(a => new C.Periode(a.UserId, a.ProjetId, a.Debut, a.Fin, a.Lancement)).ToList();

        switch (type)
        {
            case C.IngenieurDevis:
            {
                var periodes = await ParProjet(Fonctions.IngenieurDevis);
                var remises = await devis.RemisesAsync(periodes.Select(p => p.CibleId).Distinct().ToList());
                var livrables = periodes.Select(p => p.CibleId).Distinct().Select(id =>
                {
                    var dates = remises.TryGetValue(id, out var r) ? r.DevisRemis.Select(Jour).ToList() : [];
                    return new C.Livrable(id, dates, dates.Count > 0);
                }).ToList();
                return (periodes, livrables);
            }
            case C.Ingenieur:
            {
                // La pré-exécution n'existe qu'en post-tension : les projets d'autres activités ne comptent pas pour ce rôle.
                var periodes = (await ParProjet(Fonctions.Ingenieur)).Where(p => postTension.Contains(p.CibleId)).ToList();
                var remises = await devis.RemisesAsync(periodes.Select(p => p.CibleId).Distinct().ToList());
                var livrables = periodes.Select(p => p.CibleId).Distinct().Select(id =>
                {
                    DateOnly? le = remises.TryGetValue(id, out var r) && r.PreExecutionValidee is { } v ? Jour(v) : null;
                    return new C.Livrable(id, le is { } d ? [d] : [], le is not null);
                }).ToList();
                return (periodes, livrables);
            }
            case C.Etude:
            {
                var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).Select(d => new { d.Id, d.EtudeTermineeLe }).ToListAsync();
                var dalleIds = dalles.Select(d => d.Id).ToList();
                var periodes = (await db.AffectationsEtude.AsNoTracking().Where(a => dalleIds.Contains(a.DalleId)).ToListAsync())
                    .Select(a => new C.Periode(a.UserId, a.DalleId, a.Debut, a.Fin, a.Lancement)).ToList();
                var livrables = dalles.Select(d => new C.Livrable(d.Id, d.EtudeTermineeLe is { } t ? [Jour(t)] : [], d.EtudeTermineeLe is not null)).ToList();
                return (periodes, livrables);
            }
            case C.Dessinateur:
            {
                var dalleIds = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).Select(d => d.Id).ToListAsync();
                var periodes = (await db.AffectationsExecution.AsNoTracking().Where(a => dalleIds.Contains(a.DalleId)).ToListAsync())
                    .Select(a => new C.Periode(a.UserId, a.DalleId, a.Debut, a.Fin, a.Lancement)).ToList();
                var plans = await EtapesFaitesAsync(db, 1, dalleIds);
                var livrables = dalleIds.Select(id => new C.Livrable(id, plans.TryGetValue(id, out var f) ? [Jour(f)] : [], plans.ContainsKey(id))).ToList();
                return (periodes, livrables);
            }
            case C.ChefChantier:
            {
                // Décidé le 2026-12-14 : un projet compte pour un, toutes activités de réalisation. Le projet est remis à la dernière dalle
                // arrivée à l'étape 11 (post-tension), ou quand toutes ses zones sont terminées (autre activité).
                var periodes = await ParProjet(Fonctions.ChefChantier);
                var projetIds = periodes.Select(p => p.CibleId).Distinct().ToList();
                var dalles = await db.Dalles.AsNoTracking().Where(d => projetIds.Contains(d.ProjetId)).Select(d => new { d.Id, d.ProjetId }).ToListAsync();
                var dalleIds = dalles.Select(d => d.Id).ToList();
                var finales = await EtapesFaitesAsync(db, Etapes.Total, dalleIds);
                var activites = await db.Activites.AsNoTracking().Include(a => a.Etapes).ToDictionaryAsync(a => a.Code);
                var faites = (await db.EtapesZone.AsNoTracking().Where(e => dalleIds.Contains(e.DalleId) && e.FaitLe != null).ToListAsync()).ToLookup(e => e.DalleId);
                DateOnly? RemiseZone(Guid zoneId, string activite) => activites.TryGetValue(activite, out var a)
                    ? C.RemiseZone(a.Etapes.Where(e => e.Actif).Select(e => e.Id).ToList(),
                        faites[zoneId].GroupBy(e => e.EtapeActiviteId).ToDictionary(g => g.Key, g => g.Max(e => e.FaitLe!.Value)))
                    : null;
                var livrables = projetIds.Select(id =>
                {
                    var activite = activiteDe[id];
                    var remises = dalles.Where(d => d.ProjetId == id)
                        .Select(d => activite == Activites.PostTension ? finales.TryGetValue(d.Id, out var f) ? Jour(f) : (DateOnly?)null : RemiseZone(d.Id, activite)).ToList();
                    var remise = C.RemiseProjet(remises);
                    return new C.Livrable(id, remise is { } r ? [r] : [], remise is not null);
                }).ToList();
                return (periodes, livrables);
            }
            case C.Technicien:
            {
                // Le technicien est affecté au projet de service ; chaque zone est une intervention, terminée quand ses étapes actives sont faites.
                var services = await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => a.Prestation).ToDictionaryAsync(a => a.Code);
                var projetsServices = projets.Where(p => services.ContainsKey(p.Activite)).ToDictionary(p => p.Id, p => p.Activite);
                var periodes = (await ParProjet(Fonctions.Technicien)).Where(p => projetsServices.ContainsKey(p.CibleId)).ToList();
                var projetIds = periodes.Select(p => p.CibleId).Distinct().ToList();
                var zones = await db.Dalles.AsNoTracking().Where(d => projetIds.Contains(d.ProjetId)).Select(d => new { d.Id, d.ProjetId }).ToListAsync();
                var zoneIds = zones.Select(z => z.Id).ToList();
                var faites = (await db.EtapesZone.AsNoTracking().Where(e => zoneIds.Contains(e.DalleId) && e.FaitLe != null).ToListAsync())
                    .ToLookup(e => e.DalleId);
                var livrables = zones.Select(z =>
                {
                    var actives = services[projetsServices[z.ProjetId]].Etapes.Where(e => e.Actif).Select(e => e.Id).ToList();
                    var remise = C.RemiseZone(actives, faites[z.Id].GroupBy(e => e.EtapeActiviteId).ToDictionary(g => g.Key, g => g.Max(e => e.FaitLe!.Value)));
                    return new C.Livrable(z.ProjetId, remise is { } r ? [r] : [], remise is not null);
                }).ToList();
                return (periodes, livrables);
            }
            default:
                return ([], []);
        }
    }
}
