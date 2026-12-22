using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record RemarqueInput(string? Texte);
public record LectureInput(DateTime? Jusqua);

/// <summary>Messagerie du projet : le fil des remarques, et ce que chacun en a lu.</summary>
public static class RemarquesEndpoints
{
    private const int TexteMax = 4000;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/remarques").WithTags("Projets").RequireAuthorization();

        g.MapGet("/", async (Guid id, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var rows = await db.Remarques.AsNoTracking().Include(r => r.Traces)
                .Where(r => r.ProjetId == id).OrderByDescending(r => r.CreatedAt).ToListAsync();
            return Results.Ok(rows.Select(r => Dto(r, user)));
        });

        // Suivi de lecture, par personne et par projet. Hors de /api/projets : marquer lu n'est pas écrire dans le projet,
        // qui le lit peut le faire ; l'accès au module Projets est donc contrôlé ici.
        var lecture = app.MapGroup("/api/messagerie/{id:guid}").WithTags("Projets").RequireAuthorization();
        lecture.MapGet("/", async (Guid id, ProjetsDbContext db, IHabilitations habilitations, ClaimsPrincipal user) =>
        {
            if (await habilitations.NiveauAsync(user, Habilitations.Projets) < Habilitations.Lecture) return Results.Forbid();
            return await db.Projets.AnyAsync(p => p.Id == id) ? Results.Ok(await NonLusAsync(db, id, user.UserId())) : Results.NotFound();
        });
        lecture.MapPost("/lu", async (Guid id, LectureInput input, ProjetsDbContext db, IHabilitations habilitations, BusChangements bus, ClaimsPrincipal user) =>
        {
            if (await habilitations.NiveauAsync(user, Habilitations.Projets) < Habilitations.Lecture) return Results.Forbid();
            if (!await db.Projets.AnyAsync(p => p.Id == id)) return Results.NotFound();
            var maintenant = DateTime.UtcNow;
            // Lu jusqu'au dernier message affiché : un message arrivé entre-temps reste non lu.
            var jusqua = input.Jusqua?.ToUniversalTime() is { } j && j < maintenant ? j : maintenant;
            await db.MarquerLuAsync(id, user.UserId(), jusqua);
            // Les autres fenêtres de la même personne remettent leur pastille à jour.
            bus.Publier(new Changement([$"lecture:{user.UserId()}:{id}"], user.UserId().ToString()));
            return Results.Ok(await NonLusAsync(db, id, user.UserId()));
        });

        g.MapPost("/", async (Guid id, RemarqueInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (string.IsNullOrWhiteSpace(input.Texte)) return TexteRequis();
            if (input.Texte.Trim().Length > TexteMax) return ProjetsEndpoints.Conflit($"Un message ne dépasse pas {TexteMax} caractères.");
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var r = new Remarque
            {
                ProjetId = id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Texte = input.Texte.Trim(),
            };
            db.Remarques.Add(r);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(r, user));
        });

        g.MapPut("/{rid:guid}", async (Guid id, Guid rid, RemarqueInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (string.IsNullOrWhiteSpace(input.Texte)) return TexteRequis();
            if (input.Texte.Trim().Length > TexteMax) return ProjetsEndpoints.Conflit($"Un message ne dépasse pas {TexteMax} caractères.");
            var r = await db.Remarques.Include(x => x.Traces).FirstOrDefaultAsync(x => x.Id == rid && x.ProjetId == id);
            if (r is null || r.Supprime) return Results.NotFound();
            if (r.Systeme) return ProjetsEndpoints.Conflit(TraceFigee);
            if (r.AuteurId != user.UserId()) return Results.Forbid();
            var texte = input.Texte.Trim();
            if (texte != r.Texte)
            {
                db.RemarqueTraces.Add(new RemarqueTrace { RemarqueId = r.Id, Action = "modification", AncienTexte = r.Texte, Par = user.UserName() });
                r.Texte = texte;
                r.ModifiePar = user.UserName();
                r.ModifieLe = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return Results.Ok(Dto(r, user));
        });

        g.MapDelete("/{rid:guid}", async (Guid id, Guid rid, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var r = await db.Remarques.Include(x => x.Traces).FirstOrDefaultAsync(x => x.Id == rid && x.ProjetId == id);
            if (r is null || r.Supprime) return Results.NotFound();
            if (r.Systeme) return ProjetsEndpoints.Conflit(TraceFigee);
            if (r.AuteurId != user.UserId() && !SupprimeTout(user)) return Results.Forbid();
            db.RemarqueTraces.Add(new RemarqueTrace { RemarqueId = r.Id, Action = "suppression", AncienTexte = r.Texte, Par = user.UserName() });
            r.Supprime = true;
            r.SupprimePar = user.UserName();
            r.SupprimeLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(r, user));
        });
    }

    /// <summary>Le directeur supprime le message de n'importe qui (décidé le 2026-12-22) ; le modifier reste réservé à son auteur.</summary>
    private static bool SupprimeTout(ClaimsPrincipal user) => user.IsInRole(Roles.Directeur);

    /// <summary>
    /// Un message supprimé ne reste lisible que pour le chef de projet et le directeur (décidé le 2026-12-22) : son texte n'est pas envoyé aux autres,
    /// auteur compris, ni ses versions d'avant.
    /// </summary>
    private static bool LitSupprimes(ClaimsPrincipal user) => SupprimeTout(user) || user.IsInRole(Roles.ChefProjet);

    private const string TraceFigee = "Un message automatique est une trace : il ne se modifie ni ne se supprime.";

    /// <summary>Messages non lus : ceux des autres, non supprimés, arrivés après la dernière lecture (à défaut, la mise en service de la messagerie).</summary>
    private static async Task<object> NonLusAsync(ProjetsDbContext db, Guid projetId, Guid moi)
    {
        var luLe = await db.LecturesRemarques.AsNoTracking().Where(l => (l.ProjetId == projetId && l.UserId == moi) || (l.ProjetId == Guid.Empty && l.UserId == Guid.Empty))
            .OrderByDescending(l => l.ProjetId == projetId).Select(l => (DateTime?)l.LuLe).FirstOrDefaultAsync() ?? DateTime.UnixEpoch;
        return new { nonLus = await db.Remarques.CountAsync(r => r.ProjetId == projetId && !r.Supprime && r.AuteurId != moi && r.CreatedAt > luLe), luLe };
    }

    private static IResult TexteRequis() =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["texte"] = ["Le texte est obligatoire."] });

    private static object Dto(Remarque r, ClaimsPrincipal user) => new
    {
        id = r.Id, auteur = r.AuteurNom, role = r.AuteurRole, date = r.CreatedAt,
        texte = r.Supprime ? null : r.Texte,
        supprime = r.Supprime, supprimePar = r.SupprimePar, supprimeLe = r.SupprimeLe,
        modifiePar = r.ModifiePar, modifieLe = r.ModifieLe,
        mienne = r.AuteurId == user.UserId() && !r.Systeme, supprimable = !r.Systeme && (r.AuteurId == user.UserId() || SupprimeTout(user)),
        systeme = r.Systeme, deMoi = r.AuteurId == user.UserId(),
        historique = r.Traces.Where(_ => !r.Supprime || LitSupprimes(user)).OrderByDescending(t => t.CreatedAt)
            .Select(t => new { action = t.Action, ancienTexte = t.AncienTexte, par = t.Par, date = t.CreatedAt }),
    };
}
