using Microsoft.EntityFrameworkCore;
using Progix.Modules.Messagerie.Domain;
using Progix.Modules.Messagerie.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Messagerie.Endpoints;

/// <summary>Ce que l'API rend d'une conversation, à un participant.</summary>
internal static class VuesMessagerie
{
    private const int ExtraitMax = 140;

    /// <summary>Une ligne du message, pour la liste et la cloche.</summary>
    public static string Extrait(Message m)
    {
        if (m.SupprimeLe is not null) return "Message supprimé";
        var t = string.Join(' ', (m.Texte ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (t.Length == 0) return m.Fichiers > 1 ? $"{m.Fichiers} fichiers joints" : "Fichier joint";
        if (t.Length <= ExtraitMax) return t;
        // La coupe ne sépare pas les deux moitiés d'un caractère double (émoji).
        var fin = char.IsHighSurrogate(t[ExtraitMax - 1]) ? ExtraitMax - 1 : ExtraitMax;
        return $"{t[..fin].TrimEnd()}...";
    }

    /// <summary>Personne d'une conversation : son nom d'aujourd'hui si son compte est actif, sinon le nom gardé.</summary>
    private static object Personne(Participant p, IReadOnlyDictionary<Guid, UtilisateurActif> actifs, Guid? gerant = null) => new
    {
        id = p.UserId, nom = actifs.GetValueOrDefault(p.UserId)?.Nom ?? p.UserNom, fonction = actifs.GetValueOrDefault(p.UserId)?.Fonction,
        actif = actifs.ContainsKey(p.UserId), gerant = p.UserId == gerant,
    };

    /// <summary>Conversations de la personne, la plus récemment animée d'abord.</summary>
    public static async Task<List<object>> ListeAsync(MessagerieDbContext db, IReadOnlyDictionary<Guid, UtilisateurActif> actifs, Guid moi)
    {
        var conversations = await db.Visibles(moi).AsNoTracking().Include(c => c.Participants).ToListAsync();
        var visibles = db.MessagesVisibles(moi);
        var derniers = await visibles.AsNoTracking().Where(m => !visibles.Any(x => x.ConversationId == m.ConversationId && x.Numero > m.Numero)).ToDictionaryAsync(m => m.ConversationId);
        var nonLus = await db.NonLus(moi).GroupBy(m => m.ConversationId).Select(g => new { g.Key, Nb = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Nb);
        return conversations.OrderByDescending(c => derniers.GetValueOrDefault(c.Id)?.CreatedAt ?? c.CreatedAt).Select(c =>
        {
            var autre = c.EstGroupe ? null : c.Participants.FirstOrDefault(p => p.UserId != moi);
            var d = derniers.GetValueOrDefault(c.Id);
            return (object)new
            {
                id = c.Id, groupe = c.EstGroupe, nom = c.Nom, autre = autre is null ? null : Personne(autre, actifs), participants = c.Participants.Count,
                sourdine = c.Participants.First(p => p.UserId == moi).Sourdine, nonLus = nonLus.GetValueOrDefault(c.Id),
                dernier = d is null ? null : new { date = d.CreatedAt, texte = Extrait(d), deMoi = d.AuteurId == moi, auteur = d.AuteurNom, evenement = d.Evenement },
            };
        }).ToList();
    }

    /// <summary>En-tête d'une conversation ; <c>null</c> si la personne n'en est pas participante.</summary>
    public static async Task<object?> DetailAsync(Guid id, MessagerieDbContext db, IReadOnlyDictionary<Guid, UtilisateurActif> actifs, Guid moi)
    {
        var c = await db.Visibles(moi).AsNoTracking().Include(x => x.Participants).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return null;
        var gerant = c.EstGroupe ? c.GerantActuel(actifs.Keys.ToHashSet()) : null;
        var autre = c.EstGroupe ? null : c.Participants.FirstOrDefault(p => p.UserId != moi);
        return new
        {
            id = c.Id, groupe = c.EstGroupe, nom = c.Nom, autre = autre is null ? null : Personne(autre, actifs),
            participants = c.Participants.OrderBy(p => p.DepuisNumero).ThenBy(p => p.UserNom).Select(p => Personne(p, actifs, gerant)),
            sourdine = c.Participants.First(p => p.UserId == moi).Sourdine,
            gestes = new { ecrire = autre is null || actifs.ContainsKey(autre.UserId), gerer = c.EstGroupe && gerant == moi, quitter = c.EstGroupe },
        };
    }

    public static async Task<List<object>> MessagesAsync(List<Message> messages, IFichiersLookup fichiers, Guid moi)
    {
        var joints = (await fichiers.JointsAsync(ContextesReserves.Messagerie, messages.Where(m => m.Fichiers > 0 && m.SupprimeLe is null).Select(m => m.Id).ToList())).ToLookup(f => f.CibleId);
        return messages.OrderBy(m => m.Numero).Select(m => (object)new
        {
            id = m.Id, numero = m.Numero, date = m.CreatedAt, evenement = m.Evenement, auteurId = m.AuteurId, auteur = m.AuteurNom, deMoi = m.AuteurId == moi,
            // Identifiant d'envoi, à son auteur seul : son écran reconnaît un message arrivé dont il n'a pas reçu la réponse.
            cle = m.AuteurId == moi && !m.Evenement ? m.Cle : (Guid?)null, texte = m.Texte, supprime = m.SupprimeLe is not null,
            fichiers = joints[m.Id].Select(f => new { id = f.Id, nom = f.Nom, taille = f.Taille, contentType = f.ContentType }),
        }).ToList();
    }
}
