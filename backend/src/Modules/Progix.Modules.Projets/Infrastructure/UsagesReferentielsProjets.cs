using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Projets qui portent un type de construction : leurs devis le portent aussi, par le projet.</summary>
public class UsagesTypeConstructionProjets(ProjetsDbContext db) : IUsagesTypeConstruction
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(string code, CancellationToken ct = default)
    {
        var n = await db.Projets.CountAsync(p => p.TypeConstruction == code, ct);
        return n > 0 ? [new UsageReferentiel("projet(s)", n)] : [];
    }
}

/// <summary>Projets et demandes du planning dont un commercial est le commercial : ils gardent son nom.</summary>
public class UsagesCommercialProjets(ProjetsDbContext db) : IUsagesCommercial
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default)
    {
        var n = await db.Projets.CountAsync(p => p.CommercialId == commercialId, ct);
        var demandes = await db.DemandesPlanning.CountAsync(d => d.CommercialId == commercialId, ct);
        return [.. new[] { new UsageReferentiel("projet(s)", n), new UsageReferentiel("demande(s) du planning", demandes) }.Where(u => u.Nombre > 0)];
    }
}
