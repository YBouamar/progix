using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Zones des projets auxquelles un lot de production est rattaché (fabrication des autres activités, lot 4).</summary>
public class LotsRattaches(ProjetsDbContext db) : ILotsRattaches
{
    public async Task<IReadOnlyList<RattachementLot>> RattachementsAsync(Guid lotId, CancellationToken ct = default) =>
        await (from l in db.LotsZone.AsNoTracking()
               join d in db.Dalles.AsNoTracking() on l.DalleId equals d.Id
               join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
               where l.LotId == lotId
               orderby p.Code, d.Numero
               select new RattachementLot(p.Id, p.Code + "-" + d.Suffixe, l.Quantite)).ToListAsync(ct);
}
