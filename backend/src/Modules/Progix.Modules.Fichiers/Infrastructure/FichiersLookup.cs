using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Fichiers.Infrastructure;

public class FichiersLookup(FichiersDbContext db) : IFichiersLookup
{
    public async Task<IReadOnlyList<string>> CategoriesAsync(string contexte, Guid cibleId, CancellationToken ct = default) =>
        await db.Fichiers.AsNoTracking().Where(f => f.Contexte == contexte && f.CibleId == cibleId && f.Complet && !f.Supprime && f.Categorie != null)
            .Select(f => f.Categorie!).Distinct().ToListAsync(ct);

    public Task<int> NombreAsync(string contexte, Guid cibleId, CancellationToken ct = default) =>
        db.Fichiers.CountAsync(f => f.Contexte == contexte && f.CibleId == cibleId && f.Complet && !f.Supprime, ct);

    public async Task<IReadOnlyDictionary<Guid, int>> NombresAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default) =>
        await db.Fichiers.AsNoTracking().Where(f => f.Contexte == contexte && cibleIds.Contains(f.CibleId) && f.Complet && !f.Supprime)
            .GroupBy(f => f.CibleId).Select(g => new { g.Key, Nb = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Nb, ct);

    public async Task<IReadOnlyList<FichierJoint>> JointsAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default) =>
        cibleIds.Count == 0 ? [] : await db.Fichiers.AsNoTracking().Where(f => f.Contexte == contexte && cibleIds.Contains(f.CibleId) && f.Complet && !f.Supprime)
            .OrderBy(f => f.CreatedAt).Select(f => new FichierJoint(f.Id, f.CibleId, f.Nom, f.Taille, f.ContentType)).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, EmpreinteFichiers>> EmpreintesAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default) =>
        (await db.Fichiers.AsNoTracking().Where(f => f.Contexte == contexte && cibleIds.Contains(f.CibleId) && f.Complet && !f.Supprime)
            .Select(f => new { f.Id, f.CibleId, f.Categorie, f.CreatedAt, f.AjoutePar }).ToListAsync(ct)).GroupBy(f => f.CibleId).ToDictionary(g => g.Key, g =>
        {
            var dernier = g.MaxBy(f => f.CreatedAt)!;
            var cle = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', g.Select(f => f.Id).Order()))));
            return new EmpreinteFichiers(cle, g.Select(f => f.Categorie ?? "").ToHashSet(), dernier.CreatedAt, dernier.AjoutePar);
        });
}
