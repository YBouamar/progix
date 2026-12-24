using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Messagerie.Domain;
using Progix.Modules.Messagerie.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Messagerie.Endpoints;

/// <summary>
/// Avis de la cloche pour la Messagerie, au format de /api/notifications/etapes : un seul par conversation non lue, renouvelé à chaque message,
/// éteint par la lecture. Rien d'un groupe en sourdine.
/// </summary>
public static class AvisMessagerieEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications/messagerie", async (MessagerieDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var parConversation = await db.NonLus(moi).Where(m => !m.Conversation!.Participants.Any(p => p.UserId == moi && p.Sourdine))
                .GroupBy(m => m.ConversationId).Select(g => new { g.Key, Nb = g.Count(), Dernier = g.Max(m => m.Numero) })
                .ToDictionaryAsync(g => g.Key);
            var ids = parConversation.Keys.ToList();
            var derniers = await db.NonLus(moi).AsNoTracking().Include(m => m.Conversation).Where(m => ids.Contains(m.ConversationId)
                && !db.NonLus(moi).Any(x => x.ConversationId == m.ConversationId && x.Numero > m.Numero)).ToListAsync();
            var items = derniers.Where(m => parConversation.ContainsKey(m.ConversationId)).OrderByDescending(m => m.CreatedAt).Take(50).Select(m =>
            {
                var nb = parConversation[m.ConversationId].Nb;
                return new
                {
                    id = $"{m.ConversationId:N}-conversation-{m.Id:N}", genre = "message", le = m.CreatedAt,
                    titre = m.Conversation!.EstGroupe ? $"Groupe · {m.Conversation.Nom}" : $"Message de {m.AuteurNom}",
                    texte = (nb > 1 ? $"{nb} messages non lus. " : "") + VuesMessagerie.Extrait(m), par = m.Conversation.EstGroupe ? m.AuteurNom : null,
                    lien = $"/messagerie?c={m.ConversationId}",
                };
            });
            return Results.Ok(new { maintenant = DateTime.UtcNow, items });
        }).WithTags("Messagerie").RequireAuthorization();
}
