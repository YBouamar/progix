using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <param name="Cle">Empreinte des fichiers vus à l'écran : des plans changés entre-temps ne sont pas validés à l'aveugle.</param>
public record PlansVusInput(Guid DalleId, string? Cle);
public record ValiderPlansInput(List<PlansVusInput>? Dalles);
public record RenvoyerPlansInput(Guid DalleId, string? Motif);

/// <summary>« Bons pour envoi au bureau de contrôle » (2026-12-24) : l'ingénieur d'exécution valide les plans, une ou plusieurs dalles à la fois, ou les renvoie.</summary>
public static class ControlePlansEndpoints
{
    private const string Reserve = "Seuls l'ingénieur d'exécution du projet et le chef de projet valident ou renvoient les plans d'exécution.";

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/plans").WithTags("Exécution").RequireAuthorization();

        g.MapPost("/valider", (Guid id, ValiderPlansInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            AgirAsync(id, (input.Dalles ?? []).Select(x => x.DalleId).Distinct().ToList(), db, fichiers, user, (projet, dalles, plans) =>
            {
                var refus = new List<string>();
                foreach (var d in dalles)
                {
                    var vue = input.Dalles!.First(x => x.DalleId == d.Id).Cle;
                    var motif = SituationPlans.RefusValider(plans.Situation(d.Id)) ?? (vue is not null && vue != plans.Fichiers(d.Id)?.Cle ? "ces plans viennent de changer, relisez-les" : null);
                    if (motif is not null) refus.Add($"{projet.Code}-{d.Suffixe} : {motif.TrimEnd('.')}.");
                    else Ajouter(db, d, plans, user, true, null);
                }
                return refus.Count > 0 ? $"Plans non validés. {string.Join(" ", refus)}" : null;
            }));

        // Renvoyés avec un motif : un dossier terminé se rouvre, pour que ses dessinateurs puissent le reprendre.
        g.MapPost("/renvoyer", (Guid id, RenvoyerPlansInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            AgirAsync(id, [input.DalleId], db, fichiers, user, (_, dalles, plans) =>
            {
                var d = dalles[0];
                if (SituationPlans.RefusRenvoyer(plans.Situation(d.Id), input.Motif) is { } refus) return refus;
                Ajouter(db, d, plans, user, false, input.Motif!.Trim());
                var v = plans.Version(d.Id)!;
                if (v.Etat == ExecutionDalle.Termine && !db.EnvoisBct.Any(e => e.DalleId == d.Id && e.Lettre == v.Lettre && e.AnnuleLe == null))
                    ExecutionEndpoints.Rouvrir(db.VersionsPlans.First(x => x.Id == v.Id));
                return null;
            }));
    }

    private static void Ajouter(ProjetsDbContext db, Dalle d, DossierPlans plans, ClaimsPrincipal user, bool bons, string? motif)
    {
        var v = plans.Version(d.Id)!;
        db.ControlesPlans.Add(new ControlePlans { DalleId = d.Id, VersionId = v.Id, Lettre = v.Lettre, Bons = bons, Motif = motif, Par = user.UserName(), Fichiers = plans.Fichiers(d.Id)?.Cle ?? "" });
        d.UpdatedAt = DateTime.UtcNow;
    }

    /// <param name="appliquer">Enregistre l'avis, ou renvoie le refus : toutes les dalles, ou aucune.</param>
    private static async Task<IResult> AgirAsync(Guid id, List<Guid> dalleIds, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user, Func<Projet, List<Dalle>, DossierPlans, string?> appliquer)
    {
        var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (projet is null) return Results.NotFound();
        if (!await DossierPlans.PeutValiderAsync(db, user, id)) return Results.Json(new { message = Reserve }, statusCode: StatusCodes.Status403Forbidden);
        if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
        if (projet.Activite != Activites.PostTension) return ProjetsEndpoints.Conflit("Les projets des autres activités gardent leur propre étape de contrôle.");
        if (projet.Bloque) return ProjetsEndpoints.Conflit("Projet bloqué : les étapes de chantier sont suspendues.");
        if (dalleIds.Count == 0) return ProjetsEndpoints.Conflit("Choisissez au moins une dalle.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.VerrouillerDallesAsync(dalleIds);
        var dalles = await db.Dalles.Where(d => dalleIds.Contains(d.Id) && d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
        if (dalles.Count < dalleIds.Count) return Results.NotFound();
        if (appliquer(projet, dalles, await DossierPlans.ChargerAsync(db, fichiers, dalles)) is { } refus) return ProjetsEndpoints.Conflit(refus);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(new { dalles = dalles.Count });
    }

    /// <summary>Plans d'une dalle pour l'onglet Exécution : situation, gestes permis et avis déjà donnés.</summary>
    internal static object Vue(Dalle d, DossierPlans plans, bool peut)
    {
        var s = plans.Situation(d.Id);
        return new
        {
            code = s.Code, label = s.Label, manque = s.Manque, change = s.Change, lettre = plans.Version(d.Id)?.Lettre.ToString(), cle = plans.Fichiers(d.Id)?.Cle,
            peutValider = peut && SituationPlans.RefusValider(s) is null, peutRenvoyer = peut && SituationPlans.RefusRenvoyer(s, "motif") is null,
            avis = plans.Controles(d.Id).Select(c => new { id = c.Id, lettre = c.Lettre.ToString(), bons = c.Bons, motif = c.Motif, par = c.Par, le = c.CreatedAt }),
        };
    }
}
