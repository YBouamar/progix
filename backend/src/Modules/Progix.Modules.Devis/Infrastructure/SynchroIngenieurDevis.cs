using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Ingénieur du devis du projet reporté sur ses devis en brouillon (décidé le 2026-12-14). Les devis émis gardent l'ingénieur qui les a établis.
/// </summary>
public class SynchroIngenieurDevis(DevisDbContext db, IProjetsStatut statut) : ISynchroIngenieurDevis
{
    public async Task AppliquerAsync(Guid projetId, Guid? userId, string? nom, CancellationToken ct = default)
    {
        var brouillons = await db.Devis.Where(d => d.ProjetId == projetId && d.Etat == EtatsDevis.Brouillon && d.IngenieurId != userId).ToListAsync(ct);
        foreach (var d in brouillons) { d.IngenieurId = userId; d.IngenieurNom = userId is null ? null : nom; d.UpdatedAt = DateTime.UtcNow; }
        if (brouillons.Count > 0) await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ingénieur choisi sur un devis : il devient l'ingénieur du devis du projet, puis celui de tous ses devis en brouillon.
    /// </summary>
    public async Task ChoisirAsync(Guid projetId, Guid? userId, string? nom, CancellationToken ct = default)
    {
        await statut.DefinirIngenieurDevisAsync(projetId, userId, nom, ct);
        await AppliquerAsync(projetId, userId, nom, ct);
    }

    /// <summary>
    /// Ingénieur d'un nouveau devis : celui du projet ; à défaut celui proposé, qui devient alors l'ingénieur du devis du projet
    /// (à appeler une fois le devis enregistré, voir <see cref="ApresCreationAsync"/>).
    /// </summary>
    public async Task<(PersonneAffectee? Ingenieur, bool AReporter)> PourNouveauAsync(Guid projetId, PersonneAffectee? propose, CancellationToken ct = default)
    {
        var duProjet = await statut.IngenieurDevisAsync(projetId, ct);
        return (IngenieurDuDevis.PourNouveau(duProjet, propose), duProjet is null && propose is not null);
    }

    /// <summary>Nouveau devis enregistré avec un ingénieur que le projet n'avait pas : il devient l'ingénieur du devis du projet.</summary>
    public Task ApresCreationAsync(Guid projetId, PersonneAffectee? ingenieur, bool aReporter, CancellationToken ct = default) =>
        aReporter && ingenieur is not null ? ChoisirAsync(projetId, ingenieur.Id, ingenieur.Nom, ct) : Task.CompletedTask;
}
