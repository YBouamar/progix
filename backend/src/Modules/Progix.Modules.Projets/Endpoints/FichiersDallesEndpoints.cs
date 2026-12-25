using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>« Fichiers prêts pour les plans d'exécution » (2026-12-24) : validation des fichiers dalle par dalle, dans l'onglet Pré-exécution.</summary>
public static class FichiersDallesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}").WithTags("Pré-exécution").RequireAuthorization();

        g.MapGet("/fichiers-dalles", async (Guid id, ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            var nombres = await fichiers.NombresAsync(FichiersDalle.Nom, dalles.Select(d => d.Id).ToList());
            var retenues = await passage.RetenuesAsync(dalles);
            var peut = !projet.Supprime && user.AUnRole(Policies.RolesValidationFichiersDalle);
            return Results.Ok(new { dalles = dalles.Select(d => Vue(d, nombres.GetValueOrDefault(d.Id), peut, retenues.Contains(d.Id))) });
        });

        g.MapPost("/dalles/{did:guid}/fichiers/valider", (Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, ClaimsPrincipal user) =>
            AgirAsync(id, did, db, fichiers, passage, user, async (d, nb) => FichiersDalles.RefusValider(d, nb) ?? await passage.RefusAsync(d), d => FichiersDalles.Valider(d, user.UserName())));

        // La validation transmet la dalle au bureau de dessin : une dalle plus chère que le devis attend d'abord son accord (2026-12-25).
        // « Reprendre » rouvre le dépôt ; la validation suivante prévient de nouveau le bureau de dessin.
        g.MapPost("/dalles/{did:guid}/fichiers/reprendre", (Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, ClaimsPrincipal user) =>
            AgirAsync(id, did, db, fichiers, passage, user, (d, _) => Task.FromResult(FichiersDalles.RefusReprendre(d)), FichiersDalles.Reprendre));
    }

    private static async Task<IResult> AgirAsync(Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, PassageExecution passage, ClaimsPrincipal user, Func<Dalle, int, Task<string?>> refuser, Action<Dalle> appliquer)
    {
        if (!user.AUnRole(Policies.RolesValidationFichiersDalle)) return Results.Forbid();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.VerrouillerDallesAsync([did]);
        var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
        if (d is null) return Results.NotFound();
        if (await db.Projets.AnyAsync(p => p.Id == id && p.Supprime)) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
        var nb = await fichiers.NombreAsync(FichiersDalle.Nom, did);
        if (await refuser(d, nb) is { } refus) return ProjetsEndpoints.Conflit(refus);
        appliquer(d);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(Vue(d, nb, true, await passage.RefusAsync(d) is not null));
    }

    internal static object Vue(Dalle d, int fichiers, bool peut, bool retenue) => new
    {
        dalleId = d.Id, fichiers, valides = d.FichiersValidesLe is not null, repris = d.FichiersRepris, attendue = FichiersDalles.Attendue(d), fige = FichiersDalles.Fige(d),
        valideLe = d.FichiersRepris ? null : d.FichiersValidesLe, validePar = d.FichiersRepris ? null : d.FichiersValidesPar,
        retenue = retenue ? DalleRetenue.Motif : null, peutValider = peut && !retenue && FichiersDalles.Attendue(d), peutReprendre = peut && FichiersDalles.Fige(d),
    };
}
