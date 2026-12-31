using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projets listés par la page « Projets » (décidé le 2026-12-31). Un ingénieur n'y voit que les siens. Un projet sans ingénieur ne se montre
/// qu'à la direction, à l'ingénieur en chef, à l'administrateur et au responsable administratif, et aux personnes qui y sont rattachées.
/// C'est un filtre de liste, jamais une interdiction de lire.
/// </summary>
public static class PerimetreProjets
{
    /// <summary>Fonctions qui voient aussi les projets sans ingénieur.</summary>
    public static readonly string[] RolesVoientTout = [Roles.Directeur, Roles.IngenieurChef, Roles.ChefProjet, Roles.Administrateur, Roles.ResponsableAdministratif];

    private static readonly string[] Ingenieur = [Fonctions.Ingenieur, Fonctions.IngenieurEtude];

    /// <summary>Projets d'un ingénieur : étude ou exécution en cours, commercial, ou créés par lui.</summary>
    public static IQueryable<Projet> DeLIngenieur(ProjetsDbContext db, IQueryable<Projet> projets, Guid userId) =>
        projets.Where(p => p.CreeParId == userId || p.CommercialId == userId
            || db.Affectations.Any(a => a.ProjetId == p.Id && a.Fin == null && a.UserId == userId && Ingenieur.Contains(a.Fonction)));

    public static IQueryable<Projet> Liste(ProjetsDbContext db, ClaimsPrincipal user, IQueryable<Projet> projets)
    {
        if (user.AUnRole(RolesVoientTout)) return projets;
        if (PerimetreDessin.Restreint(user)) { var plans = PerimetreDessin.Projets(db).Select(p => p.Id); return projets.Where(p => plans.Contains(p.Id)); }
        var moi = user.UserId();
        if (PerimetreIngenieur.Restreint(user)) return DeLIngenieur(db, projets, moi);
        // Les autres fonctions : les projets qui ont un ingénieur, et ceux où la personne est rattachée.
        var region = PerimetreChantier.Projets(db, moi);
        return projets.Where(p => db.Affectations.Any(a => a.ProjetId == p.Id && a.Fin == null && (Ingenieur.Contains(a.Fonction) || a.UserId == moi))
            || p.CreeParId == moi || p.CommercialId == moi || region.Contains(p.Id)
            || db.Dalles.Any(d => d.ProjetId == p.Id && (d.DessinateurId == moi || db.AffectationsExecution.Any(a => a.DalleId == d.Id && a.Fin == null && a.UserId == moi))));
    }
}

public class RattachementProjet(ProjetsDbContext db) : IRattachementProjet
{
    public Task<bool> RattacheAsync(Guid userId, Guid projetId, CancellationToken ct = default) =>
        PerimetreProjets.DeLIngenieur(db, db.Projets.Where(p => p.Id == projetId), userId).AnyAsync(ct);
}

/// <summary>Remonte des pièces du module à leur dalle puis à leur projet.</summary>
public class LiensDesPiecesProjets(ProjetsDbContext db) : ILienProjet
{
    private const string Dalle = "dalle", Envoi = "envoi_bct", Commande = "commande_usine";

    public IReadOnlyCollection<string> Genres { get; } = [Dalle, Envoi, Commande, VersionPlan.Contexte, FichiersPhotos.Nom, FichiersRapport.Nom, AdaptDalle.Contexte, EnvoiBct.ContexteRapport, ForcageEtape.ContexteRapport];

    public async Task<(string Genre, Guid Id)?> RemonterAsync(string genre, Guid id, CancellationToken ct = default)
    {
        // Ces contextes ont la dalle pour cible ; le rapport du bureau de contrôle a l'envoi.
        if (genre is FichiersPhotos.Nom or AdaptDalle.Contexte or ForcageEtape.ContexteRapport) return (Dalle, id);
        if (genre == EnvoiBct.ContexteRapport) return (Envoi, id);
        var parent = await (genre switch
        {
            Dalle => db.Dalles.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Envoi => db.EnvoisBct.Where(x => x.Id == id).Select(x => (Guid?)x.DalleId),
            Commande => db.CommandesUsine.Where(x => x.Id == id).Select(x => (Guid?)x.DalleId),
            VersionPlan.Contexte => db.VersionsPlans.Where(x => x.Id == id).Select(x => (Guid?)x.DalleId),
            _ => db.RapportsEcrasement.Where(x => x.Id == id).Select(x => (Guid?)x.DalleId),
        }).FirstOrDefaultAsync(ct);
        return parent is Guid p ? (genre == Dalle ? PerimetreIngenieur.Projet : Dalle, p) : null;
    }
}
