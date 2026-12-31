using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

public class DevisLookup(DevisDbContext db) : IDevisLookup
{
    public async Task<IReadOnlyList<Guid>> ProjetsDeLIngenieurAsync(Guid userId, CancellationToken ct = default) =>
        await db.Devis.AsNoTracking().Where(d => d.IngenieurId == userId && d.Etat != Domain.EtatsDevis.Annule && d.Etat != Domain.EtatsDevis.Remplace).Select(d => d.ProjetId).Distinct().ToListAsync(ct);

    public async Task<IReadOnlyList<DevisValide>> ValidesAsync(Guid projetId, CancellationToken ct = default)
    {
        var rows = await db.Devis.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.ProjetId == projetId && d.Etat == EtatsDevis.Valide).OrderByDescending(d => d.ValideLe).ToListAsync(ct);
        // Prix net de la dalle au devis : son prix au m² moins sa remise (un devis à l'ancien calcul porte sa remise unique sur chaque ligne).
        return rows.Select(d => new DevisValide(d.Id, d.Numero, d.Version, d.ValideLe ?? d.CreatedAt, d.NetHT,
            d.Lignes.ToDictionary(l => l.DalleId, l => l.PrixNet), d.TotalTTC,
            d.Lignes.Where(l => l.ParPoutres).Select(l => l.DalleId).ToHashSet())).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ProjetsDuCommercialAsync(Guid userId, CancellationToken ct = default) =>
        await db.Devis.AsNoTracking().Where(d => d.CommercialId == userId && d.Etat != Domain.EtatsDevis.Annule).Select(d => d.ProjetId).Distinct().ToListAsync(ct);

    public async Task<string?> DevisSurAutreSurfaceAsync(Guid dalleId, decimal surface, CancellationToken ct = default)
    {
        // Un brouillon reprend la surface à jour ; un devis remplacé ou annulé ne compte plus.
        var d = await db.Devis.AsNoTracking()
            .Where(x => (x.Etat == EtatsDevis.Envoye || x.Etat == EtatsDevis.Expire || x.Etat == EtatsDevis.Valide)
                        && !x.ParPoutres && x.Lignes.Any(l => l.DalleId == dalleId && l.Surface != surface))
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        return d is null ? null : $"{d.Numero} v{d.Version}";
    }
}
