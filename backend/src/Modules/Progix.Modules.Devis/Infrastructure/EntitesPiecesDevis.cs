using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Société d'un devis ouvert par son identifiant : fiche, versions, actions d'état, import de la trame, PDF et dossier
/// (le PDF est servi par la facturation, sous le même chemin « /api/devis/{id} »).
/// </summary>
public class EntitesPiecesDevis(DevisDbContext db) : IEntitesPieces
{
    public Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default) => famille == "devis"
        ? db.Devis.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct)
        : Task.FromResult<string?>(null);
}
