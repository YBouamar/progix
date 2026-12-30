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
        if (d.Etat == EtatsDemande.Validee && d.EnvoyeeLe is null) d.NoterEnvoi(par);
        else if (d.RefusEnvoyer() is null) d.Envoyer(par, parDevis: true);
        else return;
        d.Version++;
        d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
