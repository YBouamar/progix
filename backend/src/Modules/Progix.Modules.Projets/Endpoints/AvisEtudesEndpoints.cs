using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Avis de la cloche pour l'étude des projets (2026-12-26), au format de /api/notifications/etapes. Affectation reçue (ingénieur) et nouvelle date à fixer après l'acceptation
/// du devis (ceux qui affectent) : sept jours, jamais pour sa propre action. Échéance : la veille et le jour même à l'ingénieur d'étude, le retard aussi au directeur, au chef de projet
/// et à l'ingénieur en chef, tant que l'étude n'est pas terminée (voir <see cref="ProjetEnEtude.Echeance"/>). Rien n'est stocké ; l'identifiant porte le genre et la date, pas le jour :
/// chaque avis sonne une fois. Projets supprimés ou bloqués exclus.
/// </summary>
public static class AvisEtudesEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/etudes", async (ProjetsDbContext db, SuiviEtudes suivi, IHabilitations habilitations, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            if (await LecteurEtude.LireAsync(user, habilitations, users) is not { } lecteur) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var plancher = maintenant.AddDays(-7);
            var jour = HeureMaroc.Aujourdhui;
            var (moi, nom, affecte) = (lecteur.Id, lecteur.Nom, lecteur.Affecte);
            var items = new List<(DateTime Le, object Vue)>();
            var retards = new List<(DateTime Le, object Vue)>();
            static (DateTime, object) Vue(Projet p, string id, string genre, DateTime le, string texte, string? par, string lien, string? niveau = null) =>
                (le, new { id = $"{p.Id:N}-etude-{id}", genre, le, titre = $"Étude · {p.Libelle} ({p.Code})", texte, par, niveau, lien, projetId = p.Id });

            var recues = await (from a in db.Affectations.AsNoTracking() join p in db.Projets.AsNoTracking() on a.ProjetId equals p.Id
                                where a.Fonction == Fonctions.IngenieurEtude && a.UserId == moi && a.Fin == null && a.CreatedAt > plancher && !p.Supprime
                                    && a.AffectePar != nom && a.AffectePar != EtudeProjet.Reprise
                                select new { a, p }).ToListAsync();
            foreach (var x in recues)
                items.Add(Vue(x.p, $"affecte-{x.a.Id:N}", NotificationsEtapes.Affecte, x.a.CreatedAt, "Vous êtes l'ingénieur d'étude de ce projet.", x.a.AffectePar, $"/projets/{x.p.Id}#informations"));

            // Seuls les projets datés ont une échéance à surveiller, ou une date à renouveler.
            var miens = SuiviEtudes.DeLIngenieur(db, moi);
            foreach (var e in await suivi.ChargerAsync(SuiviEtudes.EnEtude(db).Where(p => !p.Bloque && p.DateEtude != null && (lecteur.VoitTout || miens.Contains(p.Id)))))
            {
                var p = e.Projet;
                if (e.Situation(jour) == DateEtude.Nouvelle)
                {
                    if (affecte && e.Devis.ValideLe is { } valide && valide > plancher && e.Devis.ValidePar != nom)
                        items.Add(Vue(p, $"nouvelle-{valide.Ticks}", "alerte", valide, "Devis accepté par le client : fixez une nouvelle date de livraison de l'étude.", e.Devis.ValidePar, $"/projets/{p.Id}#informations"));
                    continue;
                }
                if (e.Echeance(lecteur, jour) is not { Tue: false } a) continue;
                var enRetard = a.Genre == EcheanceEtude.Retard;
                var texte = enRetard ? $"En retard : l'étude était à livrer le {a.Date:dd/MM/yyyy}" : a.Genre == EcheanceEtude.Jour ? "Étude à livrer aujourd'hui" : "Étude à livrer demain";
                (enRetard ? retards : items).Add(Vue(p, $"{a.Genre}-{a.Date:yyyyMMdd}", "alerte", a.Le, a.Manque is null ? texte : $"{texte}, {a.Manque}", null,
                    affecte ? $"/projets/{p.Id}#informations" : LiensProjet.Etude(p.Id, e.Etape), enRetard ? DateEtude.Retard : DateEtude.Proche));
            }
            // Les retards durent : comptés à part, ils ne prennent la place d'aucun autre avis.
            return Results.Ok(new { maintenant, items = items.OrderByDescending(i => i.Le).Take(50).Concat(retards).OrderByDescending(i => i.Le).Select(i => i.Vue) });
        }).WithTags("Tableau de bord").RequireAuthorization();
}
