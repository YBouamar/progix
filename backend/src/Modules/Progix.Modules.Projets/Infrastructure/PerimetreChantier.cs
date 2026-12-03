using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Chantiers visibles par un chef de chantier ou un chef de région (décidé le 2026-12-03) : un chef de chantier suit les projets où il est affecté ;
/// un chef de région suit ceux où est affecté un chef de chantier de sa région, avec les mêmes droits qu'un chef de chantier.
/// </summary>
public static class PerimetreChantier
{
    /// <summary>Rôles limités à leur périmètre de chantiers.</summary>
    public static readonly string[] RolesLimites = [Roles.ChefChantier, Roles.ChefRegion];

    public static IQueryable<Guid> Projets(ProjetsDbContext db, Guid userId)
    {
        var regions = db.Regions.Where(r => r.Actif && r.ChefRegionId == userId).Select(r => r.Id);
        var membres = db.MembresRegion.Where(m => regions.Contains(m.RegionId)).Select(m => m.UserId);
        return db.Affectations.Where(a => a.Fonction == Fonctions.ChefChantier && a.Fin == null && (a.UserId == userId || membres.Contains(a.UserId)))
            .Select(a => a.ProjetId);
    }
}
