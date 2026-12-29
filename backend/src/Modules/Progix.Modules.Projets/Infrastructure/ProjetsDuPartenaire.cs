using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Projets non supprimés où une fiche est client, propriétaire ou intervenant (BET, BCT, laboratoire, architecte).</summary>
public class ProjetsDuPartenaire(ProjetsDbContext db) : IProjetsDuPartenaire
{
    public async Task<IReadOnlyList<string>> CodesActifsAsync(Guid partenaireId, CancellationToken ct = default) =>
        await db.Projets.AsNoTracking()
            .Where(p => !p.Supprime && (p.ClientId == partenaireId || p.ProprietaireId == partenaireId
                || db.ProjetPartenaires.Any(x => x.ProjetId == p.Id && x.PartenaireId == partenaireId)))
            .Select(p => p.Code).OrderBy(c => c).ToListAsync(ct);
}
