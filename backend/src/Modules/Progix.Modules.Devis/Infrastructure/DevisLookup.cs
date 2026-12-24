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
        // Remise par dalle (2026-12-24) : le prix net est celui de la ligne. Devis à prix libre, ou émis avant : la remise unique, comme il suit.
        // Remise au m² : elle s'applique à toute la surface, le prix net d'une dalle est son prix moins la remise ; une ligne à prix libre
        // dans une autre unité (lot 5) n'a pas de remise au m². Remise en pourcentage ou d'un montant : chaque prix baisse dans la même proportion.
        return rows.Select(d => new DevisValide(d.Id, d.Numero, d.Version, d.ValideLe ?? d.CreatedAt, d.NetHT,
            d.Lignes.ToDictionary(l => l.DalleId, l => PrixNet(d, l)), d.TotalTTC,
            d.Lignes.Where(l => l.Unite != UnitesLigne.M2).ToDictionary(l => l.DalleId, l => new QuantiteDevis(UnitesLigne.Symboles.GetValueOrDefault(l.Unite, l.Unite), l.Quantite)))).ToList();
    }

    internal static decimal PrixNet(DevisEntete d, LigneDevis l) => !d.AncienCalcul && !d.PrixLibre ? l.PrixNet : d.RemiseType == TypesRemise.M2
        ? l.Unite == UnitesLigne.M2 ? Math.Max(0, l.PrixM2 - d.RemiseM2) : l.PrixM2
        : d.TotalHT <= 0 ? l.PrixM2 : Math.Round(l.PrixM2 * d.NetHT / d.TotalHT, 2, MidpointRounding.AwayFromZero);

    public async Task<IReadOnlyList<Guid>> ProjetsDuCommercialAsync(Guid userId, CancellationToken ct = default) =>
        await db.Devis.AsNoTracking().Where(d => d.CommercialId == userId && d.Etat != Domain.EtatsDevis.Annule).Select(d => d.ProjetId).Distinct().ToListAsync(ct);

    /// <summary>Commandé des projets (activité commerciale, lot 4) : un projet sans devis validé est absent du résultat.</summary>
    public async Task<IReadOnlyDictionary<Guid, CommandeProjet>> ValidesParProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, CommandeProjet>();
        var valides = await db.Devis.AsNoTracking().Include(d => d.Lignes).Where(d => ids.Contains(d.ProjetId) && d.Etat == EtatsDevis.Valide).ToListAsync(ct);
        return valides.GroupBy(d => d.ProjetId).ToDictionary(g => g.Key, g => SuiviCommercialDevis.Commande(g.Key, g));
    }

    /// <summary>Remises des projets (charge des ingénieurs) : envoi de chaque devis, ou sa validation sans envoi ; validation de la pré-exécution.</summary>
    public async Task<IReadOnlyDictionary<Guid, RemisesProjet>> RemisesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, RemisesProjet>();
        var devis = await db.Devis.AsNoTracking().Where(d => ids.Contains(d.ProjetId) && (d.EnvoyeLe != null || d.ValideLe != null))
            .Select(d => new { d.ProjetId, Le = d.EnvoyeLe ?? d.ValideLe }).ToListAsync(ct);
        var pre = await db.PreExecutions.AsNoTracking().Where(p => ids.Contains(p.ProjetId) && p.ValideeLe != null)
            .Select(p => new { p.ProjetId, p.ValideeLe }).ToListAsync(ct);
        return devis.Select(d => d.ProjetId).Concat(pre.Select(p => p.ProjetId)).Distinct().ToDictionary(id => id, id => new RemisesProjet(id,
            devis.Where(d => d.ProjetId == id).Select(d => d.Le!.Value).Order().ToList(),
            pre.Where(p => p.ProjetId == id).Select(p => p.ValideeLe).Max()));
    }

    /// <summary>Devis validés depuis la date : référence de prix de l'estimation d'une demande de devis (décidé le 2026-12-14).</summary>
    public async Task<IReadOnlyList<DevisReference>> ValidesDepuisAsync(DateTime depuis, CancellationToken ct = default) =>
        await db.Devis.AsNoTracking().Where(d => d.Etat == EtatsDevis.Valide && d.ValideLe != null && d.ValideLe >= depuis)
            .Select(d => new DevisReference(d.Id, d.ProjetId, d.ValideLe!.Value, d.NetHT, d.SurfaceTotale)).ToListAsync(ct);

    public async Task<string?> DevisSurAutreSurfaceAsync(Guid dalleId, decimal surface, CancellationToken ct = default)
    {
        // Un brouillon reprend la surface à jour ; un devis remplacé ou annulé ne compte plus.
        var d = await db.Devis.AsNoTracking()
            .Where(x => (x.Etat == EtatsDevis.Envoye || x.Etat == EtatsDevis.Expire || x.Etat == EtatsDevis.Valide)
                        && x.Lignes.Any(l => l.DalleId == dalleId && l.Surface != surface))
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        return d is null ? null : $"{d.Numero} v{d.Version}";
    }
}
