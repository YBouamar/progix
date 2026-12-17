using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Devis dont un commercial est le commercial : un devis émis garde son nom.</summary>
public class UsagesCommercialDevis(DevisDbContext db) : IUsagesCommercial
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default)
    {
        var n = await db.Devis.CountAsync(d => d.CommercialId == commercialId, ct);
        return n > 0 ? [new UsageReferentiel("devis", n)] : [];
    }
}
