using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <param name="Lancement">Date de lancement du travail (planification, décidée le 2026-12-14) ; aujourd'hui si elle n'est pas donnée.</param>
public record AffectationInput(string Fonction, Guid UserId, DateOnly? Lancement = null);
/// <summary>Date de lancement modifiée après l'affectation.</summary>
public record LancementInput(DateOnly Date);
public record DessinateurInput(Guid? UserId);

public static class EquipeEndpoints
{
    // Qui peut être affecté, et qui peut affecter.


    /// <summary>Affecter un ingénieur (devis, ou pré-exécution et exécution) : fonctionnalité « Affecter les ingénieurs » (directeur, chef de projet et ingénieur en chef d'origine).</summary>
    internal static bool PeutIngenieurs(ClaimsPrincipal u) => u.Peut(Droits.EtudesAffectation);
    private static bool PeutDessinateurs(ClaimsPrincipal u) => u.Peut(Droits.ExecutionAffectation);
    private static bool PeutChefsChantier(ClaimsPrincipal u) => u.Peut(Droits.ChantierAffectation);

    /// <summary>Droit d'affecter ou de retirer une personne à une fonction de l'équipe du projet.</summary>
    private static bool PeutFonction(ClaimsPrincipal u, string fonction) =>
        Fonctions.EstIngenieur(fonction) || fonction == Fonctions.Technicien ? PeutIngenieurs(u) : PeutChefsChantier(u);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}").WithTags("Équipe").RequireAuthorization();

        g.MapGet("/equipe", async (Guid id, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
            Results.Ok(await Equipe(id, db, users, user)));

        g.MapPost("/equipe", (Guid id, AffectationInput input, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis, ClaimsPrincipal user) =>
            AffecterAsync(id, input, db, users, devis, user, null));

        g.MapPost("/equipe/{aid:guid}/retirer", (Guid id, Guid aid, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis, ClaimsPrincipal user) =>
            RetirerAsync(id, aid, db, users, devis, user, null));

        g.MapPut("/equipe/{aid:guid}/lancement", (Guid id, Guid aid, LancementInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
            LancementAsync(id, aid, input, db, users, user, null));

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

    /// <summary>
    /// Affecte une personne à une fonction de l'équipe du projet. <paramref name="permises"/> limite les fonctions acceptées
    /// (les ingénieurs seulement depuis le dossier d'étude) ; null les accepte toutes.
    /// </summary>
    internal static async Task<IResult> AffecterAsync(Guid id, AffectationInput input, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis,
        ClaimsPrincipal user, string[]? permises)
    {
        if (Fonctions.Qualite(input.Fonction) is not { } qualite || (permises is not null && !permises.Contains(input.Fonction))) return Results.NotFound();
        if (!PeutFonction(user, input.Fonction)) return Results.Forbid();
        var projet = await db.Projets.AsNoTracking().DeLaSociete(user).FirstOrDefaultAsync(p => p.Id == id);
        if (projet is null) return Results.NotFound();
        if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
        var personne = (await users.ParQualiteAsync(qualite)).FirstOrDefault(u => u.Id == input.UserId);
        if (personne is null) return ProjetsEndpoints.Conflit("Cette personne ne peut pas être affectée à cette fonction.");
        var actives = await db.Affectations.Where(a => a.ProjetId == id && a.Fin == null).ToListAsync();
        if (Fonctions.RefusAffecter(actives, input.Fonction, personne.Id, personne.Nom) is { } motif) return ProjetsEndpoints.Conflit(motif);
        // Un seul ingénieur par rôle à la fois : le nouveau remplace le précédent, dont l'affectation est close (l'historique reste).
        foreach (var ancien in Fonctions.AClore(actives, input.Fonction, personne.Id))
        {
            ancien.Fin = DateOnly.FromDateTime(DateTime.UtcNow);
            ancien.UpdatedAt = DateTime.UtcNow;
        }
        db.Affectations.Add(new Affectation
        {
            ProjetId = id, Fonction = input.Fonction, UserId = personne.Id, UserNom = personne.Nom, Debut = DateOnly.FromDateTime(DateTime.UtcNow),
            Lancement = input.Lancement ?? DateOnly.FromDateTime(DateTime.UtcNow),
        });
        await db.SaveChangesAsync();
        // L'ingénieur du devis du projet est aussi celui de ses devis en brouillon (décidé le 2026-12-14).
        if (input.Fonction == Fonctions.IngenieurDevis) await devis.AppliquerAsync(id, personne.Id, personne.Nom);
        return Results.Ok(await Equipe(id, db, users, user));
    }

    /// <summary>
    /// Affecte un ingénieur à l'un des deux rôles (devis, ou pré-exécution et exécution) et enregistre : l'ingénieur déjà en place dans ce rôle
    /// est remplacé (son affectation est close) ; la même personne déjà dans ce rôle le garde. Création de projet et demande de devis validée.
    /// </summary>
    internal static async Task AffecterIngenieurAsync(ProjetsDbContext db, Guid projetId, string fonction, UtilisateurFiche personne, DateOnly lancement)
    {
        var actives = await db.Affectations.Where(a => a.ProjetId == projetId && a.Fin == null).ToListAsync();
        if (Fonctions.RefusAffecter(actives, fonction, personne.Id, personne.Nom) is not null) return;
        var jour = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var ancien in Fonctions.AClore(actives, fonction, personne.Id)) { ancien.Fin = jour; ancien.UpdatedAt = DateTime.UtcNow; }
        db.Affectations.Add(new Affectation { ProjetId = projetId, Fonction = fonction, UserId = personne.Id, UserNom = personne.Nom, Debut = jour, Lancement = lancement });
        await db.SaveChangesAsync();
    }

    /// <summary>Retire une personne de l'équipe : l'affectation est close et reste dans l'historique.</summary>
    internal static async Task<IResult> RetirerAsync(Guid id, Guid aid, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis,
        ClaimsPrincipal user, string[]? permises)
    {
        var a = await db.Affectations.FirstOrDefaultAsync(x => x.Id == aid && x.ProjetId == id && x.Fin == null);
        if (a is null || (permises is not null && !permises.Contains(a.Fonction))) return Results.NotFound();
        if (!PeutFonction(user, a.Fonction)) return Results.Forbid();
        a.Fin = DateOnly.FromDateTime(DateTime.UtcNow);
        a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (a.Fonction == Fonctions.IngenieurDevis) await devis.AppliquerAsync(id, null, null);
        return Results.Ok(await Equipe(id, db, users, user));
    }

    /// <summary>Date de lancement d'une affectation de l'équipe, modifiable après l'affectation par qui peut affecter à cette fonction.</summary>
    internal static async Task<IResult> LancementAsync(Guid id, Guid aid, LancementInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user, string[]? permises)
    {
        var projet = await db.Projets.AsNoTracking().DeLaSociete(user).FirstOrDefaultAsync(p => p.Id == id);
        var a = await db.Affectations.FirstOrDefaultAsync(x => x.Id == aid && x.ProjetId == id);
        if (projet is null || a is null || (permises is not null && !permises.Contains(a.Fonction))) return Results.NotFound();
        if (!PeutFonction(user, a.Fonction)) return Results.Forbid();
        if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
        a.Lancement = input.Date;
        a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Results.Ok(await Equipe(id, db, users, user));
    }

    internal static async Task<object> Equipe(Guid id, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user)
    {
        var rows = await db.Affectations.AsNoTracking().Where(a => a.ProjetId == id).ToListAsync();
        object Liste(string fonction) => rows.Where(a => a.Fonction == fonction)
            .OrderBy(a => a.Fin != null).ThenByDescending(a => a.Debut).ThenByDescending(a => a.CreatedAt)
            .Select(a => new { id = a.Id, userId = a.UserId, nom = a.UserNom, debut = a.Debut, fin = a.Fin, lancement = a.Lancement });
        async Task<object> Candidats(string qualite) =>
            (await users.ParQualiteAsync(qualite)).Select(u => new { id = u.Id, nom = u.Nom });
        return new
        {
            // Deux rôles d'ingénieur (décidé le 2026-12-14) : le devis, puis la pré-exécution et l'exécution.
            ingenieursDevis = Liste(Fonctions.IngenieurDevis),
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
            droits = new { ingenieurs = PeutIngenieurs(user), chefsChantier = PeutChefsChantier(user), dessinateurs = PeutDessinateurs(user) },
        };
    }
}
