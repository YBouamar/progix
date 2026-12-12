using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Société des pièces de la facturation ouvertes par leur identifiant (contrôle des comptes limités à une société).</summary>
public class EntitesPiecesFacturation(FacturationDbContext db) : IEntitesPieces
{
    public Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default) => famille switch
    {
        "factures" => db.Factures.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        "avoirs" => db.Avoirs.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        // Bons de livraison et bons d'intervention : même table.
        "livraisons" => db.BonsLivraison.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        // Encaissement : annulation, retour d'impayé et reçu.
        "encaissements" => db.Encaissements.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        "depenses" => db.Depenses.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        "contrats" => db.Contrats.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        "courriers" => db.Courriers.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        _ => Task.FromResult<string?>(null),
    };
}
