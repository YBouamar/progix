using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projets qui concernent un commercial limité à son portefeuille (technico-commercial), décidé le 2026-12-14 : « pour les commerciaux le plus
/// important c'est qu'ils ne peuvent voir que les projets qui les concernent et uniquement en mode consultation ». Un projet le concerne s'il en est
/// le commercial (commercial du projet, ou d'un devis non annulé du projet, comme son tableau de bord) ou si le client du projet est dans son
/// portefeuille chez la société du projet (titulaire de la fiche commerciale, comme la balance et les impayés).
/// </summary>
public static class PerimetreCommercial
{
    /// <summary>Identifiants des projets (supprimés compris) qui concernent le commercial.</summary>
    public static async Task<HashSet<Guid>> ProjetsAsync(ProjetsDbContext db, IDevisLookup devis, IPortefeuilleCommercial portefeuille, Guid userId, CancellationToken ct = default)
    {
        var ids = (await devis.ProjetsDuCommercialAsync(userId, ct)).ToHashSet();
        ids.UnionWith(await db.Projets.AsNoTracking().Where(p => p.CommercialId == userId).Select(p => p.Id).ToListAsync(ct));
        var clients = await portefeuille.ClientsAsync(userId, ct);
        if (clients.Count > 0)
        {
            var partenaires = clients.Select(c => c.PartenaireId).Distinct().ToList();
            var candidats = await db.Projets.AsNoTracking().Where(p => partenaires.Contains(p.ClientId)).Select(p => new { p.Id, p.ClientId, p.Entite }).ToListAsync(ct);
            ids.UnionWith(candidats.Where(p => Concerne(p.ClientId, p.Entite, clients)).Select(p => p.Id));
        }
        return ids;
    }

    /// <summary>Vrai si le client du projet est tenu par le commercial chez la société du projet.</summary>
    internal static bool Concerne(Guid clientId, string entite, IReadOnlyCollection<ClientDuPortefeuille> clients) =>
        clients.Any(c => c.PartenaireId == clientId && c.Entite == entite);

    /// <summary>Projets visibles d'une liste : tous, sauf pour un commercial limité, qui ne garde que ceux qui le concernent.</summary>
    public static async Task<IQueryable<Projet>> FiltrerAsync(IQueryable<Projet> projets, System.Security.Claims.ClaimsPrincipal user, ProjetsDbContext db,
        IDevisLookup devis, IPortefeuilleCommercial portefeuille, CancellationToken ct = default)
    {
        if (!user.CommercialLimite()) return projets;
        var ids = (await ProjetsAsync(db, devis, portefeuille, user.UserId(), ct)).ToList();
        return projets.Where(p => ids.Contains(p.Id));
    }
}
