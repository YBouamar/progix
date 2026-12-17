using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Projets dont un commercial est le commercial : ils gardent son nom.</summary>
public class UsagesCommercialProjets(ProjetsDbContext db) : IUsagesCommercial
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default)
    {
        var n = await db.Projets.CountAsync(p => p.CommercialId == commercialId, ct);
        return n > 0 ? [new UsageReferentiel("projet(s)", n)] : [];
    }
}
