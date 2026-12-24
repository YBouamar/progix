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
/// Avis de la cloche pour les messages non lus de la messagerie des projets (décidé le 2026-12-22), au format de /api/notifications/etapes :
/// un avis par projet, sur son dernier message. Reçus par qui a le droit « Être prévenu des messages de tous les projets » (chef de projet à l'origine, directeur par son accès complet) pour tous les projets, et par les personnes affectées
/// au projet : équipe, études et plans des dalles, commercial, ingénieur du devis, par le dessinateur en chef pour les projets de plans d'exécution (2026-12-24), ainsi que par qui a déjà écrit dans le fil. Rien n'est stocké : l'avis disparaît quand le fil est lu.
/// </summary>
public static class AvisMessagesEndpoints
{
    private const int ExtraitMax = 140;

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/messages", async (ProjetsDbContext db, IDevisLookup devis, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            if (!user.Peut(Droits.Projets)) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var plancher = maintenant.AddDays(-7);
            var moi = user.UserId();
            var projets = db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime);
            if (!(user.Peut(Droits.MessagesAvis)))
            {
                var equipe = db.Affectations.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi).Select(a => a.ProjetId);
                var region = PerimetreChantier.Projets(db, moi);
                var dalles = db.Dalles.AsNoTracking().Where(d => db.AffectationsEtude.Any(a => a.DalleId == d.Id && a.Fin == null && a.UserId == moi)
                    || db.AffectationsExecution.Any(a => a.DalleId == d.Id && a.Fin == null && a.UserId == moi)).Select(d => d.ProjetId);
                var chiffres = await devis.ProjetsDeLIngenieurAsync(moi);
                // Qui a écrit dans le fil suit les réponses, même sans être affecté au projet.
                var ecrits = db.Remarques.AsNoTracking().Where(r => r.AuteurId == moi && !r.Systeme).Select(r => r.ProjetId);
                // Dessinateur en chef (2026-12-24) : tous les projets de plans d'exécution, sans y être affecté.
                var dessin = PerimetreDessin.Projets(db, user).Select(p => p.Id);
                var chefDessin = user.DirigeLeDessin();
                projets = projets.Where(p => (chefDessin && dessin.Contains(p.Id)) || p.CommercialId == moi || ecrits.Contains(p.Id) || equipe.Contains(p.Id) || region.Contains(p.Id) || dalles.Contains(p.Id) || chiffres.Contains(p.Id));
            }
            // Ni ses propres messages, ni les traces automatiques, ni les messages supprimés.
            var messages = await (from r in db.Remarques.AsNoTracking()
                                  join p in projets on r.ProjetId equals p.Id
                                  where !r.Supprime && !r.Systeme && r.AuteurId != moi && r.CreatedAt > plancher
                                  select new { r.Id, r.ProjetId, r.AuteurNom, r.Texte, r.CreatedAt, p.Code, p.Libelle }).ToListAsync();
            var ids = messages.Select(m => m.ProjetId).Distinct().ToList();
            var lectures = await db.LecturesRemarques.AsNoTracking().Where(l => (l.UserId == moi && ids.Contains(l.ProjetId)) || (l.ProjetId == Guid.Empty && l.UserId == Guid.Empty))
                .ToDictionaryAsync(l => l.ProjetId, l => l.LuLe);
            var service = lectures.GetValueOrDefault(Guid.Empty, DateTime.UnixEpoch);
            var items = messages.Where(m => m.CreatedAt > lectures.GetValueOrDefault(m.ProjetId, service)).GroupBy(m => m.ProjetId)
                .Select(g => (Dernier: g.MaxBy(m => m.CreatedAt)!, Nombre: g.Count())).OrderByDescending(x => x.Dernier.CreatedAt).Take(50)
                .Select(x => new
                {
                    id = $"{x.Dernier.Id:N}-message", genre = "message", le = x.Dernier.CreatedAt, titre = $"{x.Dernier.Code} · {x.Dernier.Libelle}",
                    texte = (x.Nombre > 1 ? $"{x.Nombre} messages non lus. " : "Message : ") + Extrait(x.Dernier.Texte),
                    par = x.Dernier.AuteurNom, lien = $"/projets/{x.Dernier.ProjetId}#messages",
                });
            return Results.Ok(new { maintenant, items });
        }).WithTags("Tableau de bord").RequireAuthorization();

    internal static string Extrait(string texte)
    {
        var t = string.Join(' ', texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= ExtraitMax ? $"« {t} »" : $"« {t[..ExtraitMax].TrimEnd()}... »";
    }
}
