using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record RemarqueDalleInput(string? Niveau, string? Texte);

/// <summary>
/// Remarques par dalle et par niveau (devis, pré-exécution, exécution), décidées le 2026-12-22 : ajoutées par le chef de projet et l'ingénieur en chef (fonctionnalité réglable),
/// lues par tous ceux qui voient l'onglet du niveau. Ni modification ni suppression.
/// </summary>
public static class RemarquesDallesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}").WithTags("Remarques des dalles").RequireAuthorization();

        g.MapGet("/remarques-dalles", async (Guid id, string? niveau, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!NiveauxRemarque.Tous.Contains(niveau)) return ProjetsEndpoints.Conflit("Niveau inconnu : devis, pré-exécution ou exécution.");
            if (!Voit(user, niveau!)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            var dalles = db.Dalles.Where(d => d.ProjetId == id).Select(d => d.Id);
            var rows = await db.RemarquesDalles.AsNoTracking().Where(r => r.Niveau == niveau && dalles.Contains(r.DalleId)).OrderBy(r => r.CreatedAt).ToListAsync();
            return Results.Ok(new { peutAjouter = !projet.Supprime && PeutAjouter(user), remarques = rows.Select(Dto) });
        });

        g.MapPost("/dalles/{did:guid}/remarques", async (Guid id, Guid did, RemarqueDalleInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!NiveauxRemarque.Tous.Contains(input.Niveau)) return ProjetsEndpoints.Conflit("Niveau inconnu : devis, pré-exécution ou exécution.");
            if (!PeutAjouter(user) || !Voit(user, input.Niveau!)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Texte)) return ProjetsEndpoints.Conflit("Le texte de la remarque est obligatoire.");
            if (input.Texte.Trim().Length > RemarqueDalle.TexteMax) return ProjetsEndpoints.Conflit($"Une remarque ne dépasse pas {RemarqueDalle.TexteMax} caractères.");
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null || !await db.Dalles.AnyAsync(d => d.Id == did && d.ProjetId == id)) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var r = new RemarqueDalle
            {
                DalleId = did, Niveau = input.Niveau!, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Texte = input.Texte.Trim(),
            };
            db.RemarquesDalles.Add(r);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(r));
        });
    }

    /// <summary>
    /// Ajout : fonctionnalité « Ajouter une remarque sur une dalle » (chef de projet et ingénieur en chef à l'origine). L'accès complet du directeur ne la donne pas :
    /// il lit ces remarques sans en ajouter, comme en production (à confirmer).
    /// </summary>
    internal static bool PeutAjouter(ClaimsPrincipal user) => user.Peut(Droits.RemarquesDalles) && !user.AAccesComplet();

    private static bool Voit(ClaimsPrincipal user, string niveau) => user.Peut(NiveauxRemarque.Fonctionnalite(niveau));

    private static object Dto(RemarqueDalle r) => new { id = r.Id, dalleId = r.DalleId, auteur = r.AuteurNom, role = r.AuteurRole, date = r.CreatedAt, texte = r.Texte };
}
