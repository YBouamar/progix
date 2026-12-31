using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Un devis et ses fichiers remontent à leur projet ; les fichiers de pré-exécution ont le projet pour cible.</summary>
public class LiensDesPiecesDevis(DevisDbContext db) : ILienProjet
{
    private const string Devis = "devis";

    public IReadOnlyCollection<string> Genres { get; } = [Devis, IDevisDocuments.ContexteDocuments, IDevisDocuments.ContexteTravail, IDevisDocuments.ContexteSigne, FichiersPreExecution.Code];

    public async Task<(string Genre, Guid Id)?> RemonterAsync(string genre, Guid id, CancellationToken ct = default)
    {
        if (genre == FichiersPreExecution.Code) return (PerimetreIngenieur.Projet, id);
        if (genre != Devis) return (Devis, id);
        return await db.Devis.AsNoTracking().Where(d => d.Id == id).Select(d => (Guid?)d.ProjetId).FirstOrDefaultAsync(ct) is Guid p ? (PerimetreIngenieur.Projet, p) : null;
    }
}
