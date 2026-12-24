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

        g.MapGet("/fichiers-dalles", async (Guid id, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            var nombres = await fichiers.NombresAsync(FichiersDalle.Nom, dalles.Select(d => d.Id).ToList());
            var peut = !projet.Supprime && projet.Activite == Activites.PostTension && user.Peut(Droits.FichiersDallesValidation);
            return Results.Ok(new { dalles = dalles.Select(d => Vue(d, nombres.GetValueOrDefault(d.Id), peut)) });
        });

        g.MapPost("/dalles/{did:guid}/fichiers/valider", (Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            AgirAsync(id, did, db, fichiers, user, FichiersDalles.RefusValider, d => FichiersDalles.Valider(d, user.UserName())));

        // « Reprendre » rouvre le dépôt ; la validation suivante prévient de nouveau le bureau de dessin.
        g.MapPost("/dalles/{did:guid}/fichiers/reprendre", (Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            AgirAsync(id, did, db, fichiers, user, (d, _) => FichiersDalles.RefusReprendre(d), FichiersDalles.Reprendre));
    }

    private static async Task<IResult> AgirAsync(Guid id, Guid did, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user, Func<Dalle, int, string?> refuser, Action<Dalle> appliquer)
    {
        if (!user.Peut(Droits.FichiersDallesValidation)) return Results.Json(new { message = "Votre fonction ne permet pas de valider ni de reprendre les fichiers d'une dalle." }, statusCode: StatusCodes.Status403Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.VerrouillerDallesAsync([did]);
        var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
        if (d is null) return Results.NotFound();
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == id);
        if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
        // Les autres activités n'ont pas de pré-exécution : leurs zones suivent leurs propres étapes.
        if (projet.Activite != Activites.PostTension) return ProjetsEndpoints.Conflit("Cette validation ne concerne que les dalles en post-tension.");
        var nb = await fichiers.NombreAsync(FichiersDalle.Nom, did);
        if (refuser(d, nb) is { } refus) return ProjetsEndpoints.Conflit(refus);
        appliquer(d);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(Vue(d, nb, true));
    }

    internal static object Vue(Dalle d, int fichiers, bool peut) => new
    {
        dalleId = d.Id, fichiers, valides = d.FichiersValidesLe is not null, repris = d.FichiersRepris, attendue = FichiersDalles.Attendue(d), fige = FichiersDalles.Fige(d),
        valideLe = d.FichiersRepris ? null : d.FichiersValidesLe, validePar = d.FichiersRepris ? null : d.FichiersValidesPar,
        peutValider = peut && FichiersDalles.Attendue(d), peutReprendre = peut && FichiersDalles.Fige(d),
    };
}
