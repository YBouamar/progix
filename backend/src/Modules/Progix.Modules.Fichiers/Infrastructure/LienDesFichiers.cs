using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Fichiers.Infrastructure;

/// <summary>Un fichier, ou son dépôt en cours, remonte à la pièce qui le porte.</summary>
public class LienDesFichiers(FichiersDbContext db) : ILienProjet
{
    public IReadOnlyCollection<string> Genres { get; } = ["fichier"];

    public async Task<(string Genre, Guid Id)?> RemonterAsync(string genre, Guid id, CancellationToken ct = default) =>
        await db.Fichiers.AsNoTracking().Where(f => f.Id == id).Select(f => new { f.Contexte, f.CibleId }).FirstOrDefaultAsync(ct) is { } f ? (f.Contexte, f.CibleId) : null;
}
