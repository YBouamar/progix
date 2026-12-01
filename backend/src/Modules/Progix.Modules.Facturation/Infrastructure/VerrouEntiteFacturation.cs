using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Un contrat non annulé, revenu signé et cacheté par le client, fige l'entité du projet pour les ingénieurs.</summary>
public class VerrouEntiteFacturation(FacturationDbContext db) : IVerrouEntite
{
    public async Task<string?> RefusAsync(Guid projetId, CancellationToken ct = default) =>
        await db.Contrats.Where(c => c.ProjetId == projetId && !c.Annule && c.Statut == StatutsContrat.ValideClient).Select(c => c.Numero).FirstOrDefaultAsync(ct) is { } numero
            ? $"le contrat {numero} est signé par le client" : null;
}
