using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Accessoires actifs du paramétrage, déclarés comme articles du stock unique (décidé le 2026-12-12).</summary>
public class AccessoiresCommande(ProjetsDbContext db) : IAccessoiresCommande
{
    public async Task<IReadOnlyList<BesoinStock>> AccessoiresAsync(CancellationToken ct = default) =>
        (await db.Accessoires.AsNoTracking().Where(a => a.Actif).OrderBy(a => a.Ordre).ToListAsync(ct))
        .Select(a => new BesoinStock($"accessoire:{a.Id:N}", 0, a.Libelle, a.Unite)).ToList();
}
