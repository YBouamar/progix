using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

public class DemandesPlanning(ProjetsDbContext db) : IDemandesPlanning
{
    public async Task DevisEnvoyeAsync(Guid projetId, string par, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var id = await db.DemandesPlanning.Where(x => x.ProjetId == projetId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (id is not Guid demande) return;
        await db.VerrouillerDemandeAsync(demande, ct);
        var d = await db.DemandesPlanning.FirstAsync(x => x.Id == demande, ct);
        if (d.RefusEnvoyer() is not null) return;
        d.Envoyer(par, parDevis: true);
        d.Version++;
        d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> IngenieursAsync(Guid projetId, CancellationToken ct = default) =>
        await db.IngenieursDemandes.AsNoTracking().Where(i => db.DemandesPlanning.Any(d => d.Id == i.DemandeId && d.ProjetId == projetId))
            .OrderBy(i => i.Ordre).Select(i => i.UserId).ToListAsync(ct);
}
