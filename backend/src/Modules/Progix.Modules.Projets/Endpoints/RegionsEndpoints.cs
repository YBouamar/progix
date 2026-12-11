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
/// Régions de chantier (décidé le 2026-12-03) : le directeur, le chef de projet et le responsable des chantiers créent les régions,
/// y nomment un chef de région et y rattachent les chefs de chantier. Le chef de région suit alors les chantiers de ces chefs de chantier.
/// </summary>
public static class RegionsEndpoints
{
    public record RegionInput(string? Nom, bool? Actif, Guid? ChefRegionId);
    public record MembresInput(List<Guid>? UserIds);

    private static bool Gere(ClaimsPrincipal u) => u.Peut(Droits.ChantierAffectation);

    /// <summary>Contrôle du nom d'une région, ou null s'il convient.</summary>
    internal static string? RefusNom(string? nom) =>
        string.IsNullOrWhiteSpace(nom) ? "Le nom de la région est obligatoire."
        : nom.Trim().Length > 100 ? "Le nom de la région compte au plus 100 caractères."
        : null;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/chantier/regions").WithTags("Chantier").RequireAuthorization();

        g.MapGet("/", async (ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
            !Gere(user) ? Results.Forbid() : Results.Ok(await VueAsync(db, users)));

        g.MapPost("/", async (RegionInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!Gere(user)) return Results.Forbid();
            if (RefusNom(input.Nom) is { } refus) return ProjetsEndpoints.Conflit(refus);
            var nom = input.Nom!.Trim();
            if (await db.Regions.Where(r => r.Nom.ToLower() == nom.ToLower()).Select(r => r.Nom).FirstOrDefaultAsync() is { } existante)
                return ProjetsEndpoints.Conflit($"La région « {existante} » existe déjà.");
            var ordre = (await db.Regions.MaxAsync(r => (int?)r.Ordre) ?? 0) + 1;
            db.Regions.Add(new Region { Nom = nom, Ordre = ordre });
            await db.SaveChangesAsync();
            return Results.Ok(await VueAsync(db, users));
        });

        // Renommer, activer ou désactiver, nommer le chef de région (null pour le retirer).
        g.MapPut("/{rid:guid}", async (Guid rid, RegionInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!Gere(user)) return Results.Forbid();
            var region = await db.Regions.FirstOrDefaultAsync(r => r.Id == rid);
            if (region is null) return Results.NotFound();
            if (RefusNom(input.Nom) is { } refus) return ProjetsEndpoints.Conflit(refus);
            var nom = input.Nom!.Trim();
            if (await db.Regions.Where(r => r.Id != rid && r.Nom.ToLower() == nom.ToLower()).Select(r => r.Nom).FirstOrDefaultAsync() is { } existante)
                return ProjetsEndpoints.Conflit($"La région « {existante} » existe déjà.");
            if (input.ChefRegionId is { } chefId && chefId != region.ChefRegionId)
            {
                var chef = (await users.ParQualiteAsync(Droits.QualiteChefRegion)).FirstOrDefault(u => u.Id == chefId);
                if (chef is null) return ProjetsEndpoints.Conflit("Cette personne n'est pas un chef de région actif.");
                region.ChefRegionId = chef.Id; region.ChefRegionNom = chef.Nom;
            }
            else if (input.ChefRegionId is null) { region.ChefRegionId = null; region.ChefRegionNom = null; }
            region.Nom = nom;
            region.Actif = input.Actif ?? region.Actif;
            region.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await VueAsync(db, users));
        });

        // Chefs de chantier de la région : la liste remplace la précédente. Un chef de chantier rattaché ailleurs change de région.
        g.MapPut("/{rid:guid}/membres", async (Guid rid, MembresInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!Gere(user)) return Results.Forbid();
            if (!await db.Regions.AnyAsync(r => r.Id == rid)) return Results.NotFound();
            var voulus = (input.UserIds ?? []).Distinct().ToList();
            var chefs = (await users.ParQualiteAsync(Droits.QualiteChefChantier)).ToDictionary(u => u.Id);
            if (voulus.Any(id => !chefs.ContainsKey(id)))
                return ProjetsEndpoints.Conflit("Seuls des chefs de chantier actifs peuvent être rattachés à une région.");
            var existants = await db.MembresRegion.Where(m => m.RegionId == rid || voulus.Contains(m.UserId)).ToListAsync();
            db.MembresRegion.RemoveRange(existants.Where(m => m.RegionId == rid && !voulus.Contains(m.UserId)));
            foreach (var id in voulus)
            {
                var m = existants.FirstOrDefault(x => x.UserId == id);
                if (m is null) db.MembresRegion.Add(new MembreRegion { RegionId = rid, UserId = id, UserNom = chefs[id].Nom });
                else if (m.RegionId != rid) { m.RegionId = rid; m.UserNom = chefs[id].Nom; m.UpdatedAt = DateTime.UtcNow; }
            }
            await db.SaveChangesAsync();
            return Results.Ok(await VueAsync(db, users));
        });

        // Suppression d'une région créée par erreur : refusée tant qu'elle a un chef de région ou des chefs de chantier.
        g.MapDelete("/{rid:guid}", async (Guid rid, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!Gere(user)) return Results.Forbid();
            var region = await db.Regions.FirstOrDefaultAsync(r => r.Id == rid);
            if (region is null) return Results.NotFound();
            if (region.ChefRegionId is not null || await db.MembresRegion.AnyAsync(m => m.RegionId == rid))
                return ProjetsEndpoints.Conflit("Retirez d'abord le chef de région et les chefs de chantier, ou désactivez la région.");
            db.Regions.Remove(region);
            await db.SaveChangesAsync();
            return Results.Ok(await VueAsync(db, users));
        });
    }

    private static async Task<object> VueAsync(ProjetsDbContext db, IUtilisateursLookup users)
    {
        var regions = await db.Regions.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Nom).ToListAsync();
        var membres = await db.MembresRegion.AsNoTracking().OrderBy(m => m.UserNom).ToListAsync();
        var chefsChantier = await users.ParQualiteAsync(Droits.QualiteChefChantier);
        var chefsRegion = await users.ParQualiteAsync(Droits.QualiteChefRegion);
        return new
        {
            regions = regions.Select(r => new
            {
                id = r.Id, nom = r.Nom, actif = r.Actif, chefRegionId = r.ChefRegionId, chefRegionNom = r.ChefRegionNom,
                membres = membres.Where(m => m.RegionId == r.Id).Select(m => new { userId = m.UserId, nom = m.UserNom }),
            }),
            chefsRegion = chefsRegion.OrderBy(u => u.Nom).Select(u => new { id = u.Id, nom = u.Nom }),
            chefsChantier = chefsChantier.OrderBy(u => u.Nom).Select(u => new
            {
                id = u.Id, nom = u.Nom, regionId = membres.FirstOrDefault(m => m.UserId == u.Id)?.RegionId,
            }),
        };
    }
}
