using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>Tableau de répartition des projets par ingénieur, et avis de conformité d'une dalle. La charge des dessinateurs se suit dans le menu Exécution.</summary>
public static class RepartitionEndpoints
{


    public record ConformiteInput(bool? Conforme, string? Remarque);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Avis de conformité d'une dalle réalisée. Non conforme : la remarque est obligatoire.
        app.MapPut("/api/projets/{id:guid}/dalles/{did:guid}/conformite", async (Guid id, Guid did, ConformiteInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Conformite)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (d.EtapesFaites < Etapes.Total) return ProjetsEndpoints.Conflit("L'avis de conformité se donne une fois les 11 étapes de la dalle faites.");
            if (input.Conforme == false && string.IsNullOrWhiteSpace(input.Remarque)) return ProjetsEndpoints.Conflit("Indiquez pourquoi la dalle n'est pas conforme.");
            d.Conforme = input.Conforme;
            d.ConformiteRemarque = input.Conforme == false ? input.Remarque!.Trim() : null;
            d.ConformitePar = input.Conforme is null ? null : user.UserName();
            d.ConformiteLe = input.Conforme is null ? null : DateTime.UtcNow;
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = d.Id, conforme = d.Conforme, remarque = d.ConformiteRemarque, par = d.ConformitePar, le = d.ConformiteLe });
        }).WithTags("Suivi de chantier").RequireAuthorization();

        var g = app.MapGroup("/api/repartition").WithTags("Répartition").RequireAuthorization();

        // Projets en cours et leurs ingénieurs, dans chacun des deux rôles.
        g.MapGet("/ingenieurs", async (ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ChargeIngenieurs)) return Results.Forbid();
            var projets = await db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && p.Statut != StatutsProjet.Termine).OrderByDescending(p => p.DateCreation).ToListAsync();
            var ids = projets.Select(p => p.Id).ToList();
            var affectations = await db.Affectations.AsNoTracking().Where(a => ids.Contains(a.ProjetId) && Fonctions.Ingenieurs.Contains(a.Fonction) && a.Fin == null).ToListAsync();
            var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).Select(d => new { d.ProjetId, d.EtapesFaites }).ToListAsync();
            return Results.Ok(new
            {
                personnes = (await users.ParQualiteAsync(Droits.QualiteIngenieur)).OrderBy(u => u.Nom).Select(u => new { id = u.Id, nom = u.Nom }),
                projets = projets.Select(p => new
                {
                    id = p.Id, code = p.Code, libelle = p.Libelle, statut = p.Statut, statutLabel = StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut), bloque = p.Bloque,
                    dalles = dalles.Count(d => d.ProjetId == p.Id), realisees = dalles.Count(d => d.ProjetId == p.Id && d.EtapesFaites >= Etapes.Total),
                    // Deux rôles (décidé le 2026-12-14) : ingénieur de pré-exécution et d'exécution, et ingénieur du devis.
                    ingenieurs = affectations.Where(a => a.ProjetId == p.Id && a.Fonction == Fonctions.Ingenieur).Select(a => new { affectationId = a.Id, userId = a.UserId }),
                    ingenieursDevis = affectations.Where(a => a.ProjetId == p.Id && a.Fonction == Fonctions.IngenieurDevis).Select(a => new { affectationId = a.Id, userId = a.UserId }),
                }),
            });
        });
    }
}
