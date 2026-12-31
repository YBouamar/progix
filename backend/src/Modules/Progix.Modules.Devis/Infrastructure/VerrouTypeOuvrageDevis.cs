using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Un prix déjà calculé (devis quel que soit son état, ou pré-exécution) fige le type d'ouvrage du projet.</summary>
public class VerrouTypeOuvrageDevis(DevisDbContext db) : IVerrouTypeOuvrage
{
    public async Task<string?> RefusAsync(Guid projetId, CancellationToken ct = default) =>
        await db.Devis.AnyAsync(d => d.ProjetId == projetId && d.TotalHT > 0, ct) ? "un devis de ce projet est déjà chiffré"
        : await db.PreExecutions.AnyAsync(p => p.ProjetId == projetId && p.TotalHT > 0, ct) ? "la pré-exécution de ce projet est déjà chiffrée"
        : null;
}
