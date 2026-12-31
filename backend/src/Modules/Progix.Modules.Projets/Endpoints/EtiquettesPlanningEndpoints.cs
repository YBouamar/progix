using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Projets.Endpoints.PlanningEndpoints;

namespace Progix.Modules.Projets.Endpoints;

public record EtiquetteInput(string? Libelle, string? Couleur);

/// <summary>Étiquette telle que l'écran la montre sur une demande.</summary>
public record EtiquettePosee(Guid Id, string Libelle, string Couleur);

/// <summary>Étiquettes de couleur des demandes du planning (décidé le 2026-12-31).</summary>
public static class EtiquettesPlanningEndpoints
{
    private const string Reservees = "Seuls l'ingénieur en chef, le chef de projet et le directeur gèrent les étiquettes.";

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/planning").WithTags("Planning").RequireAuthorization();

        g.MapPost("/etiquettes", async (EtiquetteInput input, Contexte c) =>
        {
            if (!AccesPlanning.Etiquette(c.User)) return Interdit(Reservees);
            var e = new EtiquettePlanning();
            if (await AppliquerAsync(e, input, c.Db) is { } refus) return refus;
            c.Db.EtiquettesPlanning.Add(e);
            await c.Db.SaveChangesAsync();
            return Results.Created($"/api/planning/etiquettes/{e.Id}", new EtiquettePosee(e.Id, e.Libelle, e.Couleur));
        });

        g.MapPut("/etiquettes/{id:guid}", async (Guid id, EtiquetteInput input, Contexte c) =>
        {
            if (!AccesPlanning.Etiquette(c.User)) return Interdit(Reservees);
            var e = await c.Db.EtiquettesPlanning.FindAsync(id);
            if (e is null) return Results.NotFound();
            if (await AppliquerAsync(e, input, c.Db) is { } refus) return refus;
            e.UpdatedAt = DateTime.UtcNow;
            await c.Db.SaveChangesAsync();
            return Results.Ok(new EtiquettePosee(e.Id, e.Libelle, e.Couleur));
        });

        // Supprimée, elle quitte toutes les demandes qui la portent (cascade) ; l'écran dit d'abord combien.
        g.MapDelete("/etiquettes/{id:guid}", async (Guid id, Contexte c) =>
        {
            if (!AccesPlanning.Etiquette(c.User)) return Interdit(Reservees);
            var e = await c.Db.EtiquettesPlanning.FindAsync(id);
            if (e is null) return Results.NotFound();
            c.Db.EtiquettesPlanning.Remove(e);
            await c.Db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Pose et retrait un par un : deux personnes ne s'écrasent pas, et la version de la demande n'avance pas.
        g.MapPut("/{id:guid}/etiquettes/{etiquetteId:guid}", (Guid id, Guid etiquetteId, Contexte c) => EtiqueterAsync(c, id, etiquetteId, true));
        g.MapDelete("/{id:guid}/etiquettes/{etiquetteId:guid}", (Guid id, Guid etiquetteId, Contexte c) => EtiqueterAsync(c, id, etiquetteId, false));
    }

    private static async Task<IResult> EtiqueterAsync(Contexte c, Guid demandeId, Guid etiquetteId, bool poser)
    {
        if (!AccesPlanning.Etiquette(c.User)) return Interdit(Reservees);
        await using var tx = await c.Db.Database.BeginTransactionAsync();
        await c.Db.VerrouillerDemandeAsync(demandeId);
        var d = await c.Acces.Visibles(c.User).Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.Id == demandeId);
        if (d is null) return Results.NotFound();
        if (d.RefusModifier() is { } refus) return ProjetsEndpoints.Conflit(refus);
        var posee = await c.Db.EtiquettesDemandes.FindAsync(demandeId, etiquetteId);
        if (poser && posee is null)
        {
            if (!await c.Db.EtiquettesPlanning.AnyAsync(e => e.Id == etiquetteId)) return ProjetsEndpoints.Conflit("Cette étiquette n'existe plus.");
            c.Db.EtiquettesDemandes.Add(new EtiquetteDemande { DemandeId = demandeId, EtiquetteId = etiquetteId });
        }
        else if (!poser && posee is not null) c.Db.EtiquettesDemandes.Remove(posee);
        else return Results.Ok(await DetailAsync(d, c.Db, c.Acces, c.Habilitations, c.User));
        // La demande est annoncée aux écrans ouverts, sans changer de version : les saisies en cours ne sont pas refusées.
        d.UpdatedAt = DateTime.UtcNow;
        await c.Db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(await DetailAsync(d, c.Db, c.Acces, c.Habilitations, c.User));
    }

    private static async Task<IResult?> AppliquerAsync(EtiquettePlanning e, EtiquetteInput i, ProjetsDbContext db)
    {
        var libelle = i.Libelle?.Trim() ?? "";
        var erreurs = new Dictionary<string, string[]>();
        if (libelle.Length == 0) erreurs["libelle"] = ["Le libellé est obligatoire."];
        else if (libelle.Length > EtiquettePlanning.LibelleMax) erreurs["libelle"] = [$"Au plus {EtiquettePlanning.LibelleMax} caractères."];
        if (!EtiquettePlanning.Couleurs.Contains(i.Couleur)) erreurs["couleur"] = ["Choisissez une couleur de la palette."];
        if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
        var autres = await db.EtiquettesPlanning.AsNoTracking().Where(x => x.Id != e.Id).Select(x => x.Libelle).ToListAsync();
        if (autres.Any(x => string.Equals(x, libelle, StringComparison.OrdinalIgnoreCase))) return ProjetsEndpoints.Conflit("Une étiquette porte déjà ce libellé.");
        e.Libelle = libelle;
        e.Couleur = i.Couleur!;
        return null;
    }

    /// <summary>Étiquettes de chaque demande, dans l'ordre de leur création : le même partout.</summary>
    internal static async Task<ILookup<Guid, EtiquettePosee>> PoseesAsync(ProjetsDbContext db, List<Guid> demandeIds)
    {
        var lignes = await (from l in db.EtiquettesDemandes
                            join e in db.EtiquettesPlanning on l.EtiquetteId equals e.Id
                            where demandeIds.Contains(l.DemandeId)
                            orderby e.CreatedAt, e.Libelle
                            select new { l.DemandeId, e.Id, e.Libelle, e.Couleur }).ToListAsync();
        return lignes.ToLookup(x => x.DemandeId, x => new EtiquettePosee(x.Id, x.Libelle, x.Couleur));
    }
}
