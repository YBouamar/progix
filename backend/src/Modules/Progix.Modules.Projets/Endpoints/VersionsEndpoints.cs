using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record VersionInput(string? Commentaire);

/// <summary>Versions des plans d'exécution d'une dalle.</summary>
public static class VersionsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/dalles/{did:guid}/versions").WithTags("Suivi de chantier").RequireAuthorization();

        g.MapGet("/", async (Guid id, Guid did, ProjetsDbContext db, PassageExecution passage, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var dalle = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(d => d.Id == did && d.ProjetId == id);
            return projet is null || dalle is null ? Results.NotFound() : Results.Ok(await Vue(db, passage, projet, dalle, user));
        });

        g.MapPost("/", async (Guid id, Guid did, VersionInput input, ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(FichiersPlans.Roles)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var dalle = await db.Dalles.FirstOrDefaultAsync(d => d.Id == did && d.ProjetId == id);
            if (projet is null || dalle is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");

            if (await CreerAsync(db, fichiers, passage, dalle, input.Commentaire, user) is { } motif) return ProjetsEndpoints.Conflit(motif);
            return Results.Ok(await Vue(db, passage, projet, dalle, user));
        });
    }

    /// <summary>
    /// Crée la version suivante des plans de la dalle, qui ouvre un dossier d'exécution. Renvoie le motif du refus, ou null.
    /// La version précédente doit contenir des fichiers et son dossier ne doit plus être en cours.
    /// La première attend l'accord d'une dalle plus chère que le devis (2026-12-25).
    /// </summary>
    public static async Task<string?> CreerAsync(ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, Dalle dalle, string? commentaire, ClaimsPrincipal user)
    {
        if (dalle.EtapesFaites >= Etapes.ValidationBct) return VersionPlan.Fige;
        if (await db.EnvoisBct.AsNoTracking().FirstOrDefaultAsync(e => e.DalleId == dalle.Id && e.Reponse == null && e.AnnuleLe == null) is { } parti) return CircuitPlansBct.PlansPartis(parti);
        var derniere = await db.VersionsPlans.Where(v => v.DalleId == dalle.Id).OrderByDescending(v => v.Lettre).FirstOrDefaultAsync();
        char lettre;
        if (derniere is null)
        {
            if (await passage.RefusAsync(dalle) is { } retenue) return retenue;
            lettre = dalle.Version; // la première version garde la lettre de départ de la dalle
        }
        else
        {
            if (derniere.Etat != ExecutionDalle.Arrete && await fichiers.NombreAsync(VersionPlan.Contexte, derniere.Id) == 0)
                return $"La version {derniere.Lettre} ne contient encore aucun fichier.";
            if (ExecutionDalle.RefusOuvrir(derniere.Etat, derniere.Lettre, true) is { } enCours) return enCours;
            if (derniere.Lettre >= 'Z') return "La dalle a atteint la dernière lettre de version.";
            lettre = (char)(derniere.Lettre + 1);
        }
        db.VersionsPlans.Add(new VersionPlan
        {
            DalleId = dalle.Id, Lettre = lettre, CreePar = user.UserName(),
            Commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim(),
        });
        dalle.Version = lettre;
        dalle.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Ce qui manque pour valider l'étape « Plans d'exécution », ou null si la dernière version est complète.</summary>
    public static async Task<string?> ManqueAsync(ProjetsDbContext db, IFichiersLookup fichiers, Guid dalleId)
    {
        var derniere = await db.VersionsPlans.AsNoTracking().Where(v => v.DalleId == dalleId).OrderByDescending(v => v.Lettre).FirstOrDefaultAsync();
        if (derniere is null) return "Créez une version des plans d'exécution avant de valider l'étape.";
        var categories = await fichiers.CategoriesAsync(VersionPlan.Contexte, derniere.Id);
        var manque = new List<string>();
        if (!categories.Contains(VersionPlan.Plan)) manque.Add("le plan d'exécution");
        if (!categories.Contains(VersionPlan.Modele)) manque.Add("le modèle de calcul");
        return manque.Count == 0 ? null : $"Il manque {string.Join(" et ", manque)} dans la version {derniere.Lettre}.";
    }

    private static async Task<object> Vue(ProjetsDbContext db, PassageExecution passage, Projet projet, Dalle dalle, ClaimsPrincipal user)
    {
        var versions = await db.VersionsPlans.AsNoTracking().Where(v => v.DalleId == dalle.Id).OrderByDescending(v => v.Lettre).ToListAsync();
        var retenue = await passage.RefusAsync(dalle);
        return new
        {
            retenue,
            dalle = DallesEndpoints.Dto(dalle, projet.Code),
            peutCreer = retenue is null && !projet.Supprime && !await db.EnvoisBct.AnyAsync(e => e.DalleId == dalle.Id && e.Reponse == null && e.AnnuleLe == null) && dalle.EtapesFaites < Etapes.ValidationBct && user.AUnRole(FichiersPlans.Roles),
            fige = dalle.EtapesFaites >= Etapes.ValidationBct,
            versions = versions.Select((v, i) => new
            {
                id = v.Id, lettre = v.Lettre.ToString(), commentaire = v.Commentaire, creePar = v.CreePar, date = v.CreatedAt, courante = i == 0,
            }),
        };
    }
}
