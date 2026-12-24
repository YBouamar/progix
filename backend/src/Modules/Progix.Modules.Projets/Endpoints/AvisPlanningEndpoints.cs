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
/// Avis de la cloche pour le planning des demandes (décidé le 2026-12-23), au format de /api/notifications/etapes : affectation reçue depuis moins de
/// sept jours, et date limite proche ou dépassée, pour les ingénieurs affectés et pour qui affecte (chef de projet et directeur à l'origine). Rien n'est stocké.
/// L'identifiant d'une alerte porte son genre et sa date limite : le passage au retard, ou une nouvelle date, préviennent de nouveau.
/// </summary>
public static class AvisPlanningEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/planning", async (AccesPlanning acces, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            if (!AccesPlanning.Voit(user)) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var plancher = maintenant.AddDays(-7);
            var jour = HeureMaroc.Aujourdhui;
            var demain = jour.AddDays(1);
            var moi = user.UserId();
            var nom = user.UserName();
            var affecte = AccesPlanning.Affecte(user);
            var demandes = await acces.Visibles(user).AsNoTracking().Include(d => d.Ingenieurs)
                .Where(d => EtatsDemande.Ouvertes.Contains(d.Etat) && (d.Ingenieurs.Any(i => i.UserId == moi && i.AffecteLe > plancher)
                    || (d.DateLimite <= demain && (affecte || d.Ingenieurs.Any(i => i.UserId == moi))))).ToListAsync();

            var items = new List<(DateTime Le, object Vue)>();
            foreach (var d in demandes)
            {
                void Avis(string id, string genre, DateTime le, string texte, string? par, string? niveau = null) =>
                    items.Add((le, new { id = $"{d.Id:N}-planning-{id}", genre, le, titre = $"Planning · {d.Libelle}", texte, par, niveau, lien = $"/planning?demande={d.Id}" }));
                var mienne = d.Ingenieurs.FirstOrDefault(i => i.UserId == moi);
                // On n'est pas prévenu de s'être affecté soi-même, ni deux fois : l'ingénieur d'une demande de devis validée reçoit déjà l'avis « Devis à établir ».
                var parValidation = d.DemandeDevisId is not null && mienne?.AffecteLe <= d.TransformeeLe;
                if (mienne is not null && !parValidation && mienne.AffecteLe > plancher && mienne.AffectePar != nom)
                    Avis($"affecte-{mienne.AffecteLe.Ticks}", "affecte", mienne.AffecteLe, d.DateLimite is { } l ? $"Demande affectée, à envoyer le {l:dd/MM/yyyy} au plus tard" : "Demande affectée, sans date limite", mienne.AffectePar);

                var alerte = AlerteDemande.Pour(d.DateLimite, d.Etat, jour);
                if (alerte == AlerteDemande.Aucune || d.DateLimite is not { } limite || (!affecte && mienne is null)) continue;
                // Début de l'alerte : le jour où elle commence, ou plus tard si la date ou l'affectation sont plus récentes.
                var le = HeureMaroc.DebutUtc(alerte == AlerteDemande.Retard ? limite.AddDays(1) : limite.AddDays(-1));
                if (d.DateLimiteFixeeLe > le) le = d.DateLimiteFixeeLe.Value;
                if (!affecte && mienne!.AffecteLe > le) le = mienne.AffecteLe;
                var quand = alerte == AlerteDemande.Retard ? $"En retard : la date limite d'envoi était le {limite:dd/MM/yyyy}" : limite == jour ? "À envoyer aujourd'hui" : "À envoyer demain";
                Avis($"{alerte}-{limite:yyyyMMdd}", "alerte", le, d.Ingenieurs.Count == 0 ? $"{quand}, aucun ingénieur affecté" : quand, null, alerte);
            }
            return Results.Ok(new { maintenant, items = items.OrderByDescending(i => i.Le).Take(50).Select(i => i.Vue) });
        }).WithTags("Tableau de bord").RequireAuthorization();
}
