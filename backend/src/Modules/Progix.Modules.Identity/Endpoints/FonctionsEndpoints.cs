using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Identity.Domain;
using Progix.Modules.Identity.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Endpoints;

/// <summary>
/// Écran « Fonctions et droits » : une fonction est une liste de droits sur les fonctionnalités du catalogue,
/// avec ses qualités, son périmètre et sa page d'arrivée. Aucune fonction n'est figée, mais au moins une personne active
/// garde toujours l'accès complet, et l'on ne peut pas se retirer à soi-même la gestion des fonctions.
/// </summary>
public static class FonctionsEndpoints
{
    public record CreationInput(string? Label, string? CopieDe);
    /// <param name="Niveaux">Niveau par fonctionnalité ; une fonctionnalité absente n'est pas accordée.</param>
    public record FonctionInput(string? Label, bool AccesComplet, List<string>? Qualites, bool SeulementAffectations, string? PageArrivee, Dictionary<string, int>? Niveaux);

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/fonctions").WithTags("Fonctions et droits").RequireAuthorization().Exige(Droits.Fonctions);

        g.MapGet("/", async (IdentityModuleDbContext db, HabilitationsService service) => Results.Ok(await VueAsync(db, service)));

        // Nouvelle fonction : vide, ou copie des réglages d'une fonction existante.
        g.MapPost("/", async (CreationInput input, IdentityModuleDbContext db, RoleManager<AppRole> roles, HabilitationsService service, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Fonctions, Droits.Modification)) return Results.Forbid();
            var label = (input.Label ?? "").Trim();
            if (await RefusNomAsync(db, label, null) is { } refus) return refus;
            var modele = string.IsNullOrEmpty(input.CopieDe) ? null : await db.Roles.FirstOrDefaultAsync(r => r.Name == input.CopieDe);
            if (!string.IsNullOrEmpty(input.CopieDe) && modele is null) return Conflit("Fonction à copier introuvable.");
            if (modele is { AccesComplet: true } && !user.AAccesComplet()) return Conflit("Seule une personne à accès complet peut créer une fonction à accès complet.");
            var role = new AppRole { Name = $"fonction_{Guid.NewGuid():N}"[..24], Label = label };
            var cree = await roles.CreateAsync(role);
            if (!cree.Succeeded) return Conflit(string.Join(" ", cree.Errors.Select(e => e.Description)));
            var profil = modele is null ? new Droits.Profil(false, new Dictionary<string, int>(), [], false, null)
                : DroitsFonctions.Profil(modele, await db.Droits.AsNoTracking().Where(d => d.RoleId == modele.Id).ToListAsync());
            await DroitsFonctions.AppliquerAsync(db, role, profil);
            role.ReglageManuel = true;
            role.VoitMontants = profil.Niveau(Droits.Montants) > Droits.Aucun;
            await db.SaveChangesAsync();
            service.Oublier();
            return Results.Ok(new { code = role.Name, vue = await VueAsync(db, service) });
        });

        g.MapPut("/{code}", async (string code, FonctionInput input, IdentityModuleDbContext db, HabilitationsService service, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Fonctions, Droits.Modification)) return Results.Forbid();
            var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == code);
            if (role is null) return Results.NotFound();
            var label = (input.Label ?? "").Trim();
            if (await RefusNomAsync(db, label, role.Id) is { } refus) return refus;
            if ((role.AccesComplet || input.AccesComplet) && !user.AAccesComplet())
                return Conflit("Seule une personne à accès complet modifie une fonction à accès complet ou donne cet accès.");
            var qualites = (input.Qualites ?? []).Where(q => Droits.Qualites.Any(x => x.Code == q)).Distinct().ToList();
            var niveaux = (input.Niveaux ?? []).Where(x => Droits.Trouver(x.Key) is not null && x.Value > Droits.Aucun)
                .ToDictionary(x => x.Key, x => Math.Min(x.Value, Droits.Trouver(x.Key)!.Maximum));
            var page = string.IsNullOrWhiteSpace(input.PageArrivee) ? null : input.PageArrivee.Trim();
            if (page is not null && (!page.StartsWith('/') || page.Length > 100)) return Conflit("Page d'arrivée invalide.");
            var profil = new Droits.Profil(input.AccesComplet, niveaux, qualites, input.SeulementAffectations, page);

            // Garde-fous : ne pas se retirer la gestion des fonctions, ne pas laisser l'application sans accès complet.
            var maFonction = HabilitationsService.Code(user) == code;
            if (maFonction && profil.Niveau(Droits.Fonctions) < Droits.Modification)
                return Conflit("Vous ne pouvez pas retirer à votre propre fonction le droit de gérer les fonctions.");
            if (role.AccesComplet && !input.AccesComplet && !await AutreAccesCompletAsync(db, role.Id))
                return Conflit("Au moins une personne active doit garder l'accès complet : donnez-le d'abord à une autre fonction portée par quelqu'un.");

            role.Label = label;
            await DroitsFonctions.AppliquerAsync(db, role, profil);
            role.ReglageManuel = true;
            role.VoitMontants = profil.Niveau(Droits.Montants) > Droits.Aucun;
            await db.SaveChangesAsync();
            service.Oublier();
            return Results.Ok(new { code, vue = await VueAsync(db, service) });
        });

        // Une fonction se supprime tant que personne ne la porte.
        g.MapDelete("/{code}", async (string code, IdentityModuleDbContext db, RoleManager<AppRole> roles, HabilitationsService service, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Fonctions, Droits.Suppression)) return Results.Forbid();
            var role = await roles.FindByNameAsync(code);
            if (role is null) return Results.NotFound();
            if (await db.UserRoles.AnyAsync(u => u.RoleId == role.Id)) return Conflit("Des utilisateurs portent cette fonction : donnez-leur une autre fonction avant de la supprimer.");
            if (role.AccesComplet && !user.AAccesComplet()) return Conflit("Seule une personne à accès complet supprime une fonction à accès complet.");
            db.Droits.RemoveRange(await db.Droits.Where(d => d.RoleId == role.Id).ToListAsync());
            db.Habilitations.RemoveRange(await db.Habilitations.Where(h => h.RoleId == role.Id).ToListAsync());
            await db.SaveChangesAsync();
            await roles.DeleteAsync(role);
            service.Oublier();
            return Results.Ok(new { code = (string?)null, vue = await VueAsync(db, service) });
        });
    }

    private static async Task<IResult?> RefusNomAsync(IdentityModuleDbContext db, string label, Guid? sauf)
    {
        if (label.Length is < 2 or > 100) return Results.ValidationProblem(new Dictionary<string, string[]> { ["label"] = ["Le nom de la fonction compte de 2 à 100 caractères."] });
        var bas = label.ToLower();
        return await db.Roles.AnyAsync(r => r.Id != sauf && r.Label.ToLower() == bas) ? Conflit("Une fonction porte déjà ce nom.") : null;
    }

    /// <summary>Vrai si une autre fonction à accès complet est portée par au moins une personne active.</summary>
    private static Task<bool> AutreAccesCompletAsync(IdentityModuleDbContext db, Guid roleId) =>
        (from ur in db.UserRoles
         join r in db.Roles on ur.RoleId equals r.Id
         join u in db.Users on ur.UserId equals u.Id
         where r.AccesComplet && r.Id != roleId && u.IsActive
         select ur.UserId).AnyAsync();

    private static async Task<object> VueAsync(IdentityModuleDbContext db, HabilitationsService service)
    {
        service.Oublier();
        var fonctions = await service.FonctionsAsync();
        var roles = await db.Roles.AsNoTracking().ToListAsync();
        var porteurs = await db.UserRoles.GroupBy(u => u.RoleId).Select(x => new { x.Key, Nb = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Nb);
        return new
        {
            groupes = Droits.Catalogue.Select(f => f.Groupe).Distinct().Select(gr => new
            {
                label = gr,
                fonctionnalites = Droits.Catalogue.Where(f => f.Groupe == gr).Select(f => new { code = f.Code, label = f.Label, action = f.Action, maximum = f.Maximum }),
            }),
            qualites = Droits.Qualites.Select(q => new { code = q.Code, label = q.Label }),
            fonctions = roles.Where(r => r.Name is not null && fonctions.ContainsKey(r.Name)).OrderBy(r => r.Label).Select(r =>
            {
                var p = fonctions[r.Name!].Profil;
                return new
                {
                    code = r.Name, label = r.Label, accesComplet = p.AccesComplet, qualites = p.Qualites, seulementAffectations = p.SeulementAffectations,
                    pageArrivee = p.PageArrivee, utilisateurs = porteurs.GetValueOrDefault(r.Id), niveaux = p.Niveaux,
                };
            }),
        };
    }
}
