using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Avis de l'activité commerciale pour la cloche, au même format que /api/notifications/etapes ({ maintenant, items }) : la cloche lira les deux
/// sources (lot 13). Chacun ne lit et ne marque que ses propres avis.
/// </summary>
public static class AvisEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/notifications/commercial").WithTags("Commercial").RequireAuthorization();

        g.MapGet("/", async (DateTime? depuis, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var limite = depuis ?? DateTime.UtcNow.AddDays(-7);
            var items = await db.Avis.AsNoTracking().Where(a => a.UserId == moi && a.CreatedAt >= limite).OrderByDescending(a => a.CreatedAt).Take(100)
                .Select(a => new { id = a.Id, genre = a.Genre, le = a.CreatedAt, titre = a.Titre, texte = a.Texte, par = a.Par, lien = a.Lien, lu = a.Lu })
                .ToListAsync();
            return Results.Ok(new { maintenant = DateTime.UtcNow, items });
        });

        g.MapPost("/{id:guid}/lu", async (Guid id, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var n = await db.Avis.Where(a => a.Id == id && a.UserId == moi).ExecuteUpdateAsync(s => s.SetProperty(a => a.Lu, true));
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });

        g.MapPost("/tout-lu", async (CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            await db.Avis.Where(a => a.UserId == moi && !a.Lu).ExecuteUpdateAsync(s => s.SetProperty(a => a.Lu, true));
            return Results.NoContent();
        });
    }
}
