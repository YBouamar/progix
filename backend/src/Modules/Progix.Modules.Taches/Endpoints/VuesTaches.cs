using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Taches.Domain;
using Progix.Modules.Taches.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Taches.Endpoints;

/// <summary>Ce que l'API rend d'une tâche, à une personne qui la voit.</summary>
internal static class VuesTaches
{
    private static string? Heure(TimeOnly? h) => h?.ToString("HH:mm");

    /// <summary>
    /// Une personne sans accès au projet en voit le code et le libellé ; « ouvrable » dit si le lien s'affiche. Un compte limité à une société
    /// ne voit pas le nom d'un projet de l'autre (propre à la refonte).
    /// </summary>
    private static object? Projet(Guid? id, IReadOnlyDictionary<Guid, ProjetResume> projets, ClaimsPrincipal user, IReadOnlySet<Guid>? ouvrables = null) =>
        id is not Guid p ? null
        : projets.GetValueOrDefault(p) is { } x && !user.VoitEntite(x.Entite) ? new { id = p, code = "", libelle = "Projet d'une autre société", supprime = false, ouvrable = false }
        : projets.GetValueOrDefault(p) is { } r ? new { id = p, code = r.Code, libelle = r.Libelle, supprime = r.Supprime, ouvrable = ouvrables?.Contains(p) == true }
        : new { id = p, code = "", libelle = "Projet introuvable", supprime = true, ouvrable = false };

    private static object Gestes(Tache t, Guid moi)
    {
        var ouverte = t.RefusModifier() is null;
        var gere = t.Gere(moi);
        return new
        {
            modifier = gere && ouverte, annuler = gere && ouverte, rouvrir = gere && !ouverte, attente = gere && t.Etat == EtatsTache.EnCours,
            commencer = t.Etat == EtatsTache.EnAttente && t.PeutPasser(moi, EtatsTache.EnCours), realiser = ouverte && t.PeutPasser(moi, EtatsTache.Realisee),
            revenir = t.PeutRevenir(moi, DateTime.UtcNow),
        };
    }

    public static async Task<List<object>> LignesAsync(IQueryable<Tache> requete, TachesDbContext db, IProjetsLookup projetsLookup, ClaimsPrincipal user)
    {
        var moi = user.UserId();
        var taches = await requete.AsNoTracking().Include(t => t.Acteurs).ToListAsync();
        var ids = taches.Select(t => t.Id).ToList();
        var commentaires = await db.Commentaires.AsNoTracking().Where(c => ids.Contains(c.TacheId)).GroupBy(c => c.TacheId).Select(g => new { g.Key, Nb = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Nb);
        var projets = await projetsLookup.ProjetsAsync(taches.Select(t => t.ProjetId).OfType<Guid>());
        var maintenant = HeureMaroc.Maintenant;
        return taches.Select(t => (object)new
        {
            id = t.Id, titre = t.Titre, etat = t.Etat, etatLabel = EtatsTache.Labels[t.Etat], priorite = t.Priorite, prioriteLabel = PrioritesTache.Labels[t.Priorite],
            echeance = t.Echeance, heure = Heure(t.Heure), alerte = AlerteTache.Pour(t.Echeance, t.Heure, t.Etat, maintenant), termineeLe = t.TermineeLe,
            createur = new { id = t.CreateurId, nom = t.CreateurNom }, responsable = new { id = t.ResponsableId, nom = t.ResponsableNom },
            acteurs = t.Acteurs.OrderBy(a => a.UserNom).Select(a => new { id = a.UserId, nom = a.UserNom }),
            projet = Projet(t.ProjetId, projets, user), commentaires = commentaires.GetValueOrDefault(t.Id), gestes = Gestes(t, moi),
        }).ToList();
    }

    /// <summary>Détail d'une tâche, relu en base ; si la personne vient de s'en retirer, rien d'autre que cette information.</summary>
    public static async Task<object> DetailAsync(Guid id, TachesDbContext db, IProjetsLookup projetsLookup, IProjetsConsultables consultables, ClaimsPrincipal user)
    {
        var moi = user.UserId();
        var t = await db.Visibles(moi).AsNoTracking().AsSplitQuery().Include(x => x.Acteurs).Include(x => x.Commentaires).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return new { id, visible = false };
        Guid[] projet = t.ProjetId is Guid p ? [p] : [];
        return new
        {
            id = t.Id, visible = true, version = t.Version, titre = t.Titre, description = t.Description, etat = t.Etat, etatLabel = EtatsTache.Labels[t.Etat],
            priorite = t.Priorite, prioriteLabel = PrioritesTache.Labels[t.Priorite], echeance = t.Echeance, heure = Heure(t.Heure),
            alerte = AlerteTache.Pour(t.Echeance, t.Heure, t.Etat, HeureMaroc.Maintenant), projet = Projet(t.ProjetId, await projetsLookup.ProjetsAsync(projet), user, await consultables.ParmiAsync(user, projet)),
            createur = new { id = t.CreateurId, nom = t.CreateurNom }, creeLe = t.CreatedAt, responsable = new { id = t.ResponsableId, nom = t.ResponsableNom },
            acteurs = t.Acteurs.OrderBy(a => a.UserNom).Select(a => new { id = a.UserId, nom = a.UserNom }),
            termineeLe = t.TermineeLe, termineePar = t.TermineePar, annulationMotif = t.AnnulationMotif,
            commentaires = t.Commentaires.OrderBy(c => c.CreatedAt).Select(c => new { id = c.Id, auteurId = c.AuteurId, auteur = c.AuteurNom, texte = c.Texte, le = c.CreatedAt }),
            gestes = Gestes(t, moi),
        };
    }
}
