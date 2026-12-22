using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Un contrat non annulé met le projet « En réalisation » (décidé le 2026-12-22).</summary>
public class ContratsProjet(FacturationDbContext db) : IContratsProjet
{
    public Task<bool> ActifAsync(Guid projetId, CancellationToken ct = default) =>
        db.Contrats.AnyAsync(c => c.ProjetId == projetId && !c.Annule, ct);

    /// <summary>
    /// Reprise des projets qui avaient déjà un contrat avant cette règle. Rejouée à chaque démarrage sans effet : la règle tient ensuite le statut à jour.
    /// </summary>
    public static async Task ReprendreAsync(FacturationDbContext db, IProjetsStatut statut, CancellationToken ct = default)
    {
        var projets = await db.Contrats.AsNoTracking().Where(c => !c.Annule).Select(c => c.ProjetId).Distinct().ToListAsync(ct);
        if (projets.Count > 0) await statut.ReprendreContratsAsync(projets, ct);
    }
}
