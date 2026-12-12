using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>Lots de production (déclarations non annulées) et articles produits, pour le suivi des autres activités (lot 4, fabrication).</summary>
public class LotsProductionLookup(NegoceDbContext db) : ILotsProductionLookup
{
    public async Task<IReadOnlyList<LotProduction>> LotsAsync(IReadOnlyCollection<Guid> articleIds, CancellationToken ct = default)
    {
        if (articleIds.Count == 0) return [];
        var lots = await db.DeclarationsProduction.AsNoTracking().Where(d => !d.Annule && articleIds.Contains(d.ArticleId))
            .OrderByDescending(d => d.DateProduction).ThenByDescending(d => d.NumeroLot).ToListAsync(ct);
        return await AvecStatutAsync(lots, ct);
    }

    public async Task<LotProduction?> LotAsync(Guid id, CancellationToken ct = default)
    {
        var d = await db.DeclarationsProduction.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.Annule, ct);
        return d is null ? null : (await AvecStatutAsync([d], ct))[0];
    }

    public async Task<IReadOnlyList<ArticleProduit>> ArticlesProduitsAsync(CancellationToken ct = default) =>
        await db.Articles.AsNoTracking().Where(a => a.Origine == OriginesArticle.Produit).OrderBy(a => a.Designation)
            .Select(a => new ArticleProduit(a.Id, a.Code, a.Designation, a.Unite!.Symbole, a.Actif)).ToListAsync(ct);

    private async Task<List<LotProduction>> AvecStatutAsync(List<DeclarationProduction> lots, CancellationToken ct)
    {
        var ids = lots.Select(l => l.Id).ToList();
        var essais = (await db.EssaisLot.AsNoTracking().Where(e => ids.Contains(e.DeclarationId)).ToListAsync(ct)).ToLookup(e => e.DeclarationId);
        return lots.Select(d => new LotProduction(d.Id, d.NumeroLot, d.ArticleId, d.Code, d.Designation, d.Unite, d.DateProduction, d.QuantiteBonne, Essais.Statut(essais[d.Id]))).ToList();
    }
}
