using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>État de la pré-exécution d'un projet, lu par le module Projets pour refuser de nouveaux exports ADAPT une fois validée.</summary>
public class EtatPreExecution(DevisDbContext db) : IEtatPreExecution
{
    public Task<bool> EstValideeAsync(Guid projetId, CancellationToken ct = default) =>
        db.PreExecutions.AsNoTracking().AnyAsync(x => x.ProjetId == projetId && x.Etat == EtatsPreExecution.Validee, ct);
}
