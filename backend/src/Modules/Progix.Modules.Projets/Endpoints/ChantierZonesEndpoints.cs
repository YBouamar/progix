using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Pose des zones des projets hors post-tension (lot 4, étape 5), depuis le menu Chantier. Le chef de chantier ne voit que les zones des projets
/// dont il suit le chantier, et seulement ce qui le concerne : l'avancement de chaque zone et l'étape de pose, avec son procès-verbal de fin de pose
/// (décidé le 2026-12-12). Le responsable des chantiers, le chef de projet et le directeur voient tous les projets.
/// </summary>
public static class ChantierZonesEndpoints
{
    public record PoseInput(string? Remarque);

    /// <summary>Une page de chantier par activité (décidé le 2026-12-14) : sans activité demandée, toutes les zones à poser.</summary>
    internal static IQueryable<Projet> FiltreActivite(IQueryable<Projet> projets, string? activite) =>
        string.IsNullOrWhiteSpace(activite) ? projets : projets.Where(p => p.Activite == activite.Trim());

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/chantier/zones").WithTags("Chantier").RequireAuthorization();

        g.MapGet("/", async (string? activite, ProjetsDbContext db, IFichiersLookup fichiers, IDevisLookup devis, IPortefeuilleCommercial portefeuille, ClaimsPrincipal user) =>
        {
            var tous = user.Peut(Droits.ChantierAffectation) || user.AAccesComplet();
            var projets = FiltreActivite(db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && p.Activite != Activites.PostTension), activite);
            // Un commercial limité ne voit que les zones des projets qui le concernent, sans pouvoir les poser (décidé le 2026-12-14).
            if (user.CommercialLimite()) projets = await PerimetreCommercial.FiltrerAsync(projets, user, db, devis, portefeuille);
            else if (!tous) { var visibles = PerimetreChantier.Projets(db, user.UserId()); projets = projets.Where(p => visibles.Contains(p.Id)); }
            var liste = await projets.OrderBy(p => p.Code).ToListAsync();
            var codes = liste.Select(p => p.Activite).Distinct().ToList();
            var activites = await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Code);
            var ids = liste.Select(p => p.Id).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync();
            var dalleIds = dalles.Select(d => d.Id).ToList();
            var lignes = await db.EtapesZone.AsNoTracking().Where(l => dalleIds.Contains(l.DalleId)).ToListAsync();
            var chefs = await db.Affectations.AsNoTracking().Where(a => a.Fonction == Fonctions.ChefChantier && a.Fin == null && ids.Contains(a.ProjetId)).ToListAsync();
            var zones = new List<object>();
            foreach (var p in liste)
            {
                if (!activites.TryGetValue(p.Activite, out var a)) continue;
                var etapes = a.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
                if (etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Pose) is not { } pose) continue;
                var peut = await SuiviActiviteEndpoints.PeutPoserAsync(db, pose, p.Id, user);
                foreach (var d in dalles.Where(x => x.ProjetId == p.Id))
                {
                    var faites = lignes.Where(l => l.DalleId == d.Id && l.Fait).Select(l => l.EtapeActiviteId).ToHashSet();
                    var prochaine = SuiviActivite.Prochaine(etapes, faites);
                    var lp = lignes.FirstOrDefault(l => l.DalleId == d.Id && l.EtapeActiviteId == pose.Id);
                    var etat = faites.Contains(pose.Id) ? "posee" : prochaine?.Id == pose.Id ? "a_poser" : "en_attente";
                    zones.Add(new
                    {
                        projetId = p.Id, projet = $"{p.Code} · {p.Libelle}", ville = p.Ville, bloque = p.Bloque, activite = a.Libelle, activiteCode = p.Activite, dalleId = d.Id, reference = $"{p.Code}-{d.Suffixe}",
                        emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))), lieu = d.Emplacement, detail = d.Detail, surface = d.Surface,
                        etat, attente = etat == "en_attente" ? prochaine?.Libelle : null,
                        pose = new
                        {
                            etapeZoneId = lp?.Id, libelle = pose.Libelle, documentExige = SuiviActivite.DocumentExige(pose), faitPar = lp?.FaitPar, faitLe = lp?.FaitLe, remarque = lp?.Remarque,
                            documents = lp is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, lp.Id),
                            peutPoser = etat == "a_poser" && peut && !p.Bloque && !user.CommercialLimite(),
                        },
                        chefs = chefs.Where(c => c.ProjetId == p.Id).OrderBy(c => c.UserNom).Select(c => c.UserNom),
                    });
                }
            }
            return Results.Ok(zones);
        }).Exige(Droits.Chantier);

        // Fin de pose d'une zone : le procès-verbal de fin de pose est déposé sur l'étape avant (contexte « etape_zone »).
        g.MapPost("/{dalleId:guid}/poser", async (Guid dalleId, PoseInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var d = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dalleId);
            if (d is null) return Results.NotFound();
            var p = await db.Projets.AsNoTracking().FirstAsync(x => x.Id == d.ProjetId);
            if (p.Activite == Activites.PostTension) return ProjetsEndpoints.Conflit("Ce projet suit les 11 étapes de la post-tension.");
            if (p.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (p.Bloque) return ProjetsEndpoints.Conflit("Le projet est bloqué : son suivi est suspendu.");
            var etapes = (await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite)).Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
            if (etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Pose) is not { } pose) return ProjetsEndpoints.Conflit("L'activité du projet n'a pas d'étape de pose.");
            if (!await SuiviActiviteEndpoints.PeutPoserAsync(db, pose, p.Id, user)) return ProjetsEndpoints.Conflit("Seul un chef de chantier qui suit ce chantier réalise la pose.");
            var faites = (await db.EtapesZone.AsNoTracking().Where(l => l.DalleId == dalleId && l.FaitLe != null).Select(l => l.EtapeActiviteId).ToListAsync()).ToHashSet();
            var ez = await db.EtapesZone.FirstOrDefaultAsync(l => l.DalleId == dalleId && l.EtapeActiviteId == pose.Id);
            var documents = ez is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, ez.Id);
            if (SuiviActivite.Refus(pose, SuiviActivite.Prochaine(etapes, faites), true, documents) is { } refus) return ProjetsEndpoints.Conflit(refus);
            ez!.FaitLe = DateTime.UtcNow; ez.FaitPar = user.UserName(); ez.Remarque = string.IsNullOrWhiteSpace(input.Remarque) ? null : input.Remarque.Trim(); ez.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { dalleId });
        }).Exige(Droits.Chantier);
    }
}
