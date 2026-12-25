using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Dalles retenues avant l'exécution (voir <see cref="DalleRetenue"/>), relues au moment de chaque action et de chaque affichage.
/// Une erreur de lecture remonte : l'action échoue, la dalle ne passe pas.
/// </summary>
public class PassageExecution(ProjetsDbContext db, IDepassementsDevis depassements)
{
    /// <summary>Parmi ces dalles, celles qui sont retenues.</summary>
    public async Task<IReadOnlySet<Guid>> RetenuesAsync(IReadOnlyCollection<Dalle> dalles, CancellationToken ct = default)
    {
        var ids = dalles.Select(d => d.Id).ToList();
        var avecDossier = (await db.VersionsPlans.AsNoTracking().Where(v => ids.Contains(v.DalleId)).Select(v => v.DalleId).Distinct().ToListAsync(ct)).ToHashSet();
        var retenues = new HashSet<Guid>();
        foreach (var projet in dalles.Where(d => !DalleRetenue.Engagee(d, avecDossier.Contains(d.Id))).GroupBy(d => d.ProjetId))
        {
            var aValider = await depassements.AValiderAsync(projet.Key, ct);
            retenues.UnionWith(projet.Select(d => d.Id).Where(aValider.Contains));
        }
        return retenues;
    }

    /// <summary>Raison qui retient la dalle, prête à afficher, ou null.</summary>
    public async Task<string?> RefusAsync(Dalle d, CancellationToken ct = default) => (await RetenuesAsync([d], ct)).Count > 0 ? DalleRetenue.Motif : null;
}
