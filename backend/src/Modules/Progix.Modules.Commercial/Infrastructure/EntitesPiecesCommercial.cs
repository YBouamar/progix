using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Société des pièces du module ouvertes par leur identifiant : un compte limité à une société ne les ouvre pas sur l'autre (404).
/// Les fiches commerciales sont communes aux deux sociétés et n'en portent pas ; le suivi des impayés contrôle la société dans son point d'accès.
/// </summary>
public class EntitesPiecesCommercial(CommercialDbContext db) : IEntitesPieces
{
    public const string Affaires = "commercial/affaires", Reclamations = "commercial/reclamations", Plafonds = "commercial/plafonds", Ouvertures = "commercial/ouvertures",
        DemandesDevis = "commercial/demandes-devis";

    public Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default) => famille switch
    {
        Affaires => db.Affaires.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        Reclamations => db.Reclamations.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        Plafonds => db.DemandesPlafond.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        Ouvertures => db.Ouvertures.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        DemandesDevis => db.DemandesDevis.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        _ => Task.FromResult<string?>(null),
    };
}
