using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <param name="UserId">Vide : l'ingénieur est retiré.</param>
/// <param name="Version">Version lue par l'écran : une saisie faite sur une version dépassée est refusée.</param>
public record IngenieurEtudeInput(Guid? UserId, int? Version);
public record DateEtudeInput(DateOnly? Date, int? Version);

/// <summary>Ingénieur d'étude et date de livraison d'un projet (2026-12-26), les mêmes depuis la page Étude, la fiche du projet et la répartition des ingénieurs.</summary>
public static class EtudesProjetEndpoints
{
    private const string Reserve = "Seuls le chef de projet, le directeur et l'ingénieur en chef affectent l'ingénieur d'étude et fixent la date de livraison.";

    public static void Map(IEndpointRouteBuilder app)
    {
        // Lue par toute fonction qui ouvre la fiche du projet ; sans aucun montant.
        app.MapGet("/api/projets/{id:guid}/etude", (Guid id, ProjetsDbContext db, SuiviEtudes suivi, IUtilisateursLookup users, IHabilitations habilitations, ClaimsPrincipal user) =>
            DetailAsync(id, db, suivi, users, habilitations, user)).WithTags("Étude").RequireAuthorization();

        var g = app.MapGroup("/api/etudes/projets/{id:guid}").WithTags("Étude").RequireAuthorization();
        g.MapPut("/ingenieur", async (Guid id, IngenieurEtudeInput input, EtudesProjet etudes, ProjetsDbContext db, SuiviEtudes suivi, IUtilisateursLookup users, IHabilitations habilitations, ClaimsPrincipal user) =>
            Refus(user) ?? Reponse(await etudes.AffecterAsync(id, input.UserId, input.Version, user.UserName())) ?? await DetailAsync(id, db, suivi, users, habilitations, user));
        g.MapPut("/date", async (Guid id, DateEtudeInput input, EtudesProjet etudes, ProjetsDbContext db, SuiviEtudes suivi, IUtilisateursLookup users, IHabilitations habilitations, ClaimsPrincipal user) =>
            Refus(user) ?? Reponse(await etudes.FixerDateAsync(id, input.Date, input.Version, user.UserName())) ?? await DetailAsync(id, db, suivi, users, habilitations, user));
    }

    private static IResult? Refus(ClaimsPrincipal user) =>
        user.AUnRole(Policies.RolesAffectationEtude) ? null : Results.Json(new { message = Reserve }, statusCode: StatusCodes.Status403Forbidden);

    private static IResult? Reponse((EtudesProjet.Resultat Resultat, string? Refus) r) => r.Resultat switch
    {
        EtudesProjet.Resultat.Introuvable => Results.NotFound(), EtudesProjet.Resultat.Refuse => ProjetsEndpoints.Conflit(r.Refus!), _ => null,
    };

    /// <summary>Affecter et dater : ces trois fonctions, avec l'écriture sur le module Étude.</summary>
    internal static async Task<bool> PeutAffecterAsync(IHabilitations habilitations, ClaimsPrincipal user) =>
        user.AUnRole(Policies.RolesAffectationEtude) && await habilitations.NiveauAsync(user, Habilitations.Etude) >= Habilitations.Ecriture;

    private static async Task<IResult> DetailAsync(Guid id, ProjetsDbContext db, SuiviEtudes suivi, IUtilisateursLookup users, IHabilitations habilitations, ClaimsPrincipal user)
    {
        if (await suivi.UnAsync(id) is not { } e) return Results.NotFound();
        var actifs = await users.ParRolesAsync(EtudeProjet.RolesIngenieur);
        var peut = !e.Projet.Supprime && await PeutAffecterAsync(habilitations, user);
        var historique = await db.Affectations.AsNoTracking().Where(a => a.ProjetId == id && a.Fonction == Fonctions.IngenieurEtude && a.Fin != null)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
        return Results.Ok(new
        {
            etude = Affectation(e, actifs, HeureMaroc.Aujourdhui), peutAffecter = peut,
            ingenieurs = peut ? actifs.Select(u => new { id = u.Id, nom = u.Nom }) : [],
            historique = historique.Select(a => new { id = a.Id, nom = a.UserNom, debut = a.Debut, fin = a.Fin, par = a.AffectePar, retirePar = a.RetirePar }),
        });
    }

    /// <summary>Ingénieur, date et étape d'un projet, sous la même forme dans la page Étude et dans la fiche. Une date qui ne vaut plus est donnée à part.</summary>
    internal static object Affectation(ProjetEnEtude e, IReadOnlyCollection<UtilisateurFiche> actifs, DateOnly jour)
    {
        var p = e.Projet;
        var situation = e.Situation(jour);
        var perimee = situation == DateEtude.Nouvelle || DateEtude.Perimee(p.DateEtude, p.DateEtudePhase, p.DateEtudeFixeeLe, e.Devis.ValideLe);
        return new
        {
            projetId = p.Id, version = p.EtudeVersion,
            ingenieur = e.Ingenieur is { } a ? new { id = a.UserId, nom = a.UserNom, depuis = a.Debut, par = a.AffectePar, actif = actifs.Any(u => u.Id == a.UserId) } : null,
            date = perimee ? null : p.DateEtude, ancienneDate = perimee ? p.DateEtude : null, fixeePar = perimee ? null : p.DateEtudeFixeePar,
            situation, situationLabel = DateEtude.Labels[situation], etape = e.Etape, etapeLabel = EtapesEtude.Labels[e.Etape],
        };
    }
}
