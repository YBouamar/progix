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
/// Avis de la cloche pour l'étude des projets (2026-12-26), au format de /api/notifications/etapes : affectation reçue (ingénieur), date de livraison proche ou dépassée
/// (ingénieur et ceux qui affectent), nouvelle date à fixer après l'acceptation du devis (ceux qui affectent). Sept jours, jamais pour sa propre action. Rien n'est stocké.
/// Projets supprimés ou bloqués exclus, comme pour les étapes.
/// </summary>
public static class AvisEtudesEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/etudes", async (ProjetsDbContext db, SuiviEtudes suivi, IHabilitations habilitations, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            if (await habilitations.NiveauAsync(user, Habilitations.Etude) < Habilitations.Lecture) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var plancher = maintenant.AddDays(-7);
            var jour = HeureMaroc.Aujourdhui;
            var (moi, nom) = (user.UserId(), user.UserName());
            var affecte = await EtudesProjetEndpoints.PeutAffecterAsync(habilitations, user);
            var items = new List<(DateTime Le, object Vue)>();
            void Avis(Projet p, string id, string genre, DateTime le, string texte, string? par, string lien, string? niveau = null)
            {
                if (le > plancher && le <= maintenant) items.Add((le, new { id = $"{p.Id:N}-etude-{id}", genre, le, titre = $"Étude · {p.Libelle} ({p.Code})", texte, par, niveau, lien, projetId = p.Id }));
            }

            var recues = await (from a in db.Affectations.AsNoTracking() join p in db.Projets.AsNoTracking() on a.ProjetId equals p.Id
                                where a.Fonction == Fonctions.IngenieurEtude && a.UserId == moi && a.Fin == null && a.CreatedAt > plancher && !p.Supprime
                                    && a.AffectePar != nom && a.AffectePar != EtudeProjet.Reprise
                                select new { a, p }).ToListAsync();
            foreach (var x in recues)
                Avis(x.p, $"affecte-{x.a.Id:N}", NotificationsEtapes.Affecte, x.a.CreatedAt, "Vous êtes l'ingénieur d'étude de ce projet.", x.a.AffectePar, $"/projets/{x.p.Id}#informations");

            // Seuls les projets datés ont une échéance à surveiller, ou une date à renouveler.
            var miens = SuiviEtudes.DeLIngenieur(db, moi);
            foreach (var e in await suivi.ChargerAsync(SuiviEtudes.EnEtude(db).Where(p => !p.Bloque && p.DateEtude != null && (affecte || miens.Contains(p.Id)))))
            {
                var p = e.Projet;
                var date = p.DateEtude!.Value;
                var situation = e.Situation(jour);
                if (situation == DateEtude.Nouvelle)
                {
                    if (affecte && e.Devis.ValideLe is { } valide && e.Devis.ValidePar != nom)
                        Avis(p, $"nouvelle-{valide.Ticks}", "alerte", valide, "Devis accepté par le client : fixez une nouvelle date de livraison de l'étude.", e.Devis.ValidePar, $"/projets/{p.Id}#informations");
                    continue;
                }
                if (situation is not (DateEtude.Proche or DateEtude.Retard)) continue;
                // Début de l'alerte : le jour où elle commence, ou plus tard si la date, l'affectation ou l'acceptation du devis sont plus récentes.
                var debut = HeureMaroc.DebutUtc(situation == DateEtude.Retard ? date.AddDays(1) : date.AddDays(-1));
                var sienne = p.DateEtudeFixeeLe > debut && p.DateEtudeFixeePar == nom;
                var le = new[] { debut, p.DateEtudeFixeeLe ?? debut, affecte ? debut : e.Ingenieur?.CreatedAt ?? debut, p.DateEtudePhase == DateEtude.PourLaSuite ? e.Devis.ValideLe ?? debut : debut }.Max();
                if (sienne) continue;
                var texte = situation == DateEtude.Retard ? $"En retard : l'étude était à livrer le {date:dd/MM/yyyy}" : date == jour ? "Étude à livrer aujourd'hui" : "Étude à livrer demain";
                Avis(p, $"{situation}-{date:yyyyMMdd}", "alerte", le, e.Ingenieur is null ? $"{texte}, aucun ingénieur affecté" : texte, null,
                    affecte ? $"/projets/{p.Id}#informations" : LiensProjet.Etude(p.Id, e.Etape), situation);
            }
            return Results.Ok(new { maintenant, items = items.OrderByDescending(i => i.Le).Take(50).Select(i => i.Vue) });
        }).WithTags("Tableau de bord").RequireAuthorization();
}
