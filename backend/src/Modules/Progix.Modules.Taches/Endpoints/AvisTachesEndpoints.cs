using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Taches.Domain;
using Progix.Modules.Taches.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Taches.Endpoints;

/// <summary>
/// Avis de la cloche pour « Mes tâches » (décidé le 2026-12-24), au format de /api/notifications/etapes : tag, échéance proche ou dépassée,
/// fin d'une tâche pour son créateur, commentaires non lus. Jamais pour ses propres actions. Rien n'est stocké, sauf la dernière ouverture de la
/// tâche, qui éteint tous ses avis sauf l'échéance.
/// </summary>
public static class AvisTachesEndpoints
{
    private const int ExtraitMax = 140;

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/taches", async (TachesDbContext db, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            var plancher = maintenant.AddDays(-7);
            var local = HeureMaroc.Maintenant;
            var jour = DateOnly.FromDateTime(local);
            var demain = jour.AddDays(1);
            var moi = user.UserId();
            var taches = await db.Visibles(moi).AsNoTracking().Include(t => t.Acteurs)
                .Where(t => EtatsTache.Ouvertes.Contains(t.Etat) ? (t.ResponsableId == moi && (t.DesigneParId != moi || t.Echeance <= demain)) || t.Acteurs.Any(a => a.UserId == moi) || t.Commentaires.Any(c => c.CreatedAt > plancher && c.AuteurId != moi)
                    : t.TermineeLe > plancher || t.Commentaires.Any(c => c.CreatedAt > plancher && c.AuteurId != moi))
                .ToListAsync();
            var ids = taches.Select(t => t.Id).ToList();
            var lectures = await db.Lectures.AsNoTracking().Where(l => l.UserId == moi && ids.Contains(l.TacheId)).ToDictionaryAsync(l => l.TacheId, l => l.LuLe);
            var commentaires = (await db.Commentaires.AsNoTracking().Where(c => ids.Contains(c.TacheId) && c.CreatedAt > plancher && c.AuteurId != moi).ToListAsync()).ToLookup(c => c.TacheId);

            var items = new List<(DateTime Le, object Vue)>();
            foreach (var t in taches)
            {
                void Avis(string id, string genre, DateTime le, string texte, string? par, string? niveau = null) =>
                    items.Add((le, new { id = $"{t.Id:N}-tache-{id}", genre, le, titre = $"Tâche · {t.Titre}", texte, par, niveau, lien = $"/taches?tache={t.Id}" }));
                var lue = lectures.GetValueOrDefault(t.Id, DateTime.UnixEpoch);
                var ouverte = EtatsTache.Ouvertes.Contains(t.Etat);
                var acteur = t.Acteurs.FirstOrDefault(a => a.UserId == moi);
                var responsable = t.ResponsableId == moi;
                var pour = t.Echeance is { } e ? $", pour le {Quand(e, t.Heure)}" : "";

                if (ouverte && responsable && t.DesigneParId != moi && t.DesigneLe > lue)
                    Avis($"responsable-{t.DesigneLe.Ticks}", "affecte", t.DesigneLe, $"Vous êtes responsable de cette tâche{pour}.", t.DesignePar);
                if (ouverte && acteur is not null && acteur.AjouteParId != moi && acteur.AjouteLe > lue)
                    Avis($"acteur-{acteur.AjouteLe.Ticks}", "affecte", acteur.AjouteLe, $"Vous êtes acteur secondaire de cette tâche{pour}.", acteur.AjoutePar);

                var alerte = AlerteTache.Pour(t.Echeance, t.Heure, t.Etat, local);
                if (alerte != AlerteTache.Aucune && t.Echeance is { } echeance && (responsable || acteur is not null))
                {
                    // Début de l'alerte, ou plus tard si l'échéance ou l'arrivée sur la tâche sont plus récentes.
                    var le = new[] { AlerteTache.DebutUtc(alerte, echeance, t.Heure), t.EcheanceFixeeLe ?? DateTime.UnixEpoch, responsable ? t.DesigneLe : acteur!.AjouteLe }.Max();
                    var heure = t.Heure is { } h ? $" à {h:HH:mm}" : "";
                    Avis($"{alerte}-{echeance:yyyyMMdd}{t.Heure:HHmm}", "alerte", le,
                        alerte == AlerteTache.Retard ? $"En retard : l'échéance était le {Quand(echeance, t.Heure)}" : (echeance == jour ? "À faire aujourd'hui" : "À faire demain") + heure, null, alerte);
                }

                if (!ouverte && t.CreateurId == moi && t.TermineeParId != moi && t.TermineeLe is { } fin && fin > plancher && fin > lue)
                    Avis($"fin-{fin.Ticks}", "tache", fin, t.Etat == EtatsTache.Realisee ? "La tâche est réalisée." : $"La tâche est annulée.{(t.AnnulationMotif is null ? "" : $" Motif : {t.AnnulationMotif}")}", t.TermineePar);

                // Les commentaires d'avant l'arrivée de la personne ne sont pas des nouveautés pour elle.
                var arrivee = t.CreateurId == moi ? DateTime.UnixEpoch : responsable ? t.DesigneLe : acteur!.AjouteLe;
                var nouveaux = commentaires[t.Id].Where(c => c.CreatedAt > lue && c.CreatedAt > arrivee).OrderBy(c => c.CreatedAt).ToList();
                if (nouveaux.Count > 0)
                    Avis($"commentaire-{nouveaux[^1].Id:N}", "message", nouveaux[^1].CreatedAt, (nouveaux.Count > 1 ? $"{nouveaux.Count} commentaires non lus. " : "Commentaire : ") + Extrait(nouveaux[^1].Texte), nouveaux[^1].AuteurNom);
            }
            return Results.Ok(new { maintenant, items = items.OrderByDescending(i => i.Le).Take(50).Select(i => i.Vue) });
        }).WithTags("Mes tâches").RequireAuthorization();

    private static string Quand(DateOnly jour, TimeOnly? heure) => heure is { } h ? $"{jour:dd/MM/yyyy} à {h:HH:mm}" : $"{jour:dd/MM/yyyy}";

    private static string Extrait(string texte)
    {
        var t = string.Join(' ', texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= ExtraitMax ? $"« {t} »" : $"« {t[..ExtraitMax].TrimEnd()}... »";
    }
}
