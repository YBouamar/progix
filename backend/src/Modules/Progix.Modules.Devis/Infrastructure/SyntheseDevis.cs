using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Devis et commandes des projets pour les états de synthèse (décidés le 2026-12-17).</summary>
public class SyntheseDevis(DevisDbContext db) : ISyntheseDevis
{
    public async Task<IReadOnlyList<DevisSynthese>> DevisAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        return await db.Devis.AsNoTracking().Where(d => ids.Contains(d.ProjetId))
            .OrderBy(d => d.Numero).ThenBy(d => d.Version)
            .Select(d => new DevisSynthese(d.Id, d.Numero, d.Version, d.Variante, d.Entite, d.ProjetId, d.Etat, d.DateDevis, d.EnvoyeLe, d.ValideLe, d.AnnuleLe,
                d.NetHT, d.TotalTTC, d.CommercialNom, d.SurfaceTotale))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, CommandeProjet>> CommandesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, CommandeProjet>();
        var valides = await db.Devis.AsNoTracking().Include(d => d.Lignes)
            .Where(d => ids.Contains(d.ProjetId) && d.Etat == EtatsDevis.Valide).ToListAsync(ct);
        return valides.GroupBy(d => d.ProjetId).ToDictionary(g => g.Key, g =>
        {
            // Prix net d'une dalle : celui du devis validé le plus récent qui la contient (règle de la facture), remise de la dalle déduite.
            var prix = new Dictionary<Guid, decimal>();
            var auForfait = new HashSet<Guid>();
            foreach (var d in g.OrderByDescending(d => d.ValideLe ?? d.CreatedAt))
                foreach (var l in d.Lignes)
                    if (prix.TryAdd(l.DalleId, l.PrixNet) && l.ParPoutres) auForfait.Add(l.DalleId);
            return new CommandeProjet(g.Key, g.Sum(d => d.NetHT), g.Sum(d => d.TotalTTC), g.Min(d => d.ValideLe ?? d.CreatedAt), prix, auForfait);
        });
    }
}
