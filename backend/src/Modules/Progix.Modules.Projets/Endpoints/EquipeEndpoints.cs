using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record AffectationInput(string Fonction, Guid UserId);
public record DessinateurInput(Guid? UserId);

public static class EquipeEndpoints
{
    // Qui peut être affecté, et qui peut affecter.


    /// <summary>Affecter un ingénieur : niveau « écriture » sur le module Répartition des ingénieurs (directeur, chef de projet et ingénieur en chef d'origine).</summary>
    private static bool PeutIngenieurs(ClaimsPrincipal u) => u.Peut(Droits.EtudesAffectation);
    private static bool PeutDessinateurs(ClaimsPrincipal u) => u.Peut(Droits.ExecutionAffectation);
    private static bool PeutChefsChantier(ClaimsPrincipal u) => u.Peut(Droits.ChantierAffectation);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}").WithTags("Équipe").RequireAuthorization();

        g.MapGet("/equipe", async (Guid id, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
            Results.Ok(await Equipe(id, db, users, user, PeutIngenieurs(user))));

        g.MapPost("/equipe", async (Guid id, AffectationInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var peutIngenieurs = PeutIngenieurs(user);
            var (qualite, droit) = input.Fonction switch
            {
                Fonctions.Ingenieur => (Droits.QualiteIngenieur, peutIngenieurs),
                Fonctions.ChefChantier => (Droits.QualiteChefChantier, PeutChefsChantier(user)),
                Fonctions.Technicien => (Droits.QualiteTechnicien, peutIngenieurs),
                _ => ("", false),
            };
            if (qualite.Length == 0) return Results.NotFound();
            if (!droit) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var personne = (await users.ParQualiteAsync(qualite)).FirstOrDefault(u => u.Id == input.UserId);
            if (personne is null) return ProjetsEndpoints.Conflit("Cette personne ne peut pas être affectée à cette fonction.");
            if (await db.Affectations.AnyAsync(a => a.ProjetId == id && a.Fonction == input.Fonction && a.UserId == input.UserId && a.Fin == null))
                return ProjetsEndpoints.Conflit($"{personne.Nom} est déjà sur ce projet.");
            // Un seul ingénieur de réalisation à la fois : le nouveau remplace le précédent, dont l'affectation est close (l'historique reste).
            if (input.Fonction == Fonctions.Ingenieur)
                foreach (var ancien in await db.Affectations.Where(a => a.ProjetId == id && a.Fonction == Fonctions.Ingenieur && a.Fin == null).ToListAsync())
                {
                    ancien.Fin = DateOnly.FromDateTime(DateTime.UtcNow);
                    ancien.UpdatedAt = DateTime.UtcNow;
                }
            db.Affectations.Add(new Affectation
            {
                ProjetId = id, Fonction = input.Fonction, UserId = personne.Id, UserNom = personne.Nom, Debut = DateOnly.FromDateTime(DateTime.UtcNow),
            });
            await db.SaveChangesAsync();
            return Results.Ok(await Equipe(id, db, users, user, peutIngenieurs));
        });

        g.MapPost("/equipe/{aid:guid}/retirer", async (Guid id, Guid aid, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var peutIngenieurs = PeutIngenieurs(user);
            var a = await db.Affectations.FirstOrDefaultAsync(x => x.Id == aid && x.ProjetId == id && x.Fin == null);
            if (a is null) return Results.NotFound();
            if (!(a.Fonction is Fonctions.Ingenieur or Fonctions.Technicien ? peutIngenieurs : PeutChefsChantier(user))) return Results.Forbid();
            a.Fin = DateOnly.FromDateTime(DateTime.UtcNow);
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await Equipe(id, db, users, user, peutIngenieurs));
        });

        g.MapPut("/dalles/{did:guid}/dessinateur", async (Guid id, Guid did, DessinateurInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!PeutDessinateurs(user)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            // Même affectation que le menu Exécution : la personne choisie devient le seul dessinateur de la dalle.
            UtilisateurFiche? personne = null;
            if (input.UserId is Guid uid)
            {
                personne = (await users.ParQualiteAsync(Droits.QualiteDessinateur)).FirstOrDefault(u => u.Id == uid);
                if (personne is null) return ProjetsEndpoints.Conflit("Cette personne n'est pas dessinateur.");
            }
            await ExecutionEndpoints.DefinirSeulAsync(db, d, personne, user);
            return Results.Ok(DallesEndpoints.Dto(d, projet.Code));
        });
    }

    private static async Task<object> Equipe(Guid id, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user, bool peutIngenieurs)
    {
        var rows = await db.Affectations.AsNoTracking().Where(a => a.ProjetId == id).ToListAsync();
        object Liste(string fonction) => rows.Where(a => a.Fonction == fonction)
            .OrderBy(a => a.Fin != null).ThenByDescending(a => a.Debut).ThenByDescending(a => a.CreatedAt)
            .Select(a => new { id = a.Id, userId = a.UserId, nom = a.UserNom, debut = a.Debut, fin = a.Fin });
        async Task<object> Candidats(string qualite) =>
            (await users.ParQualiteAsync(qualite)).Select(u => new { id = u.Id, nom = u.Nom });
        return new
        {
            ingenieurs = Liste(Fonctions.Ingenieur),
            chefsChantier = Liste(Fonctions.ChefChantier),
            // Techniciens de l'équipe des services (lot 5) : plusieurs à la fois.
            techniciens = Liste(Fonctions.Technicien),
            candidats = new
            {
                techniciens = await Candidats(Droits.QualiteTechnicien),
                ingenieurs = await Candidats(Droits.QualiteIngenieur),
                chefsChantier = await Candidats(Droits.QualiteChefChantier),
                dessinateurs = await Candidats(Droits.QualiteDessinateur),
            },
            droits = new { ingenieurs = peutIngenieurs, chefsChantier = PeutChefsChantier(user), dessinateurs = PeutDessinateurs(user) },
        };
    }
}
