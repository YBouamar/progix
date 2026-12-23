using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Ligne du planning d'une demande de devis (décidé le 2026-12-23) : créée une seule fois, elle suit la décision prise sur l'écran de la demande.</summary>
public class PlanningDemandesDevis(ProjetsDbContext db) : IPlanningDemandesDevis
{
    public Task EnregistrerAsync(DemandeDevisPlanning demande, CancellationToken ct = default) => AgirAsync(demande, d =>
    {
        // Annulation interrompue avant d'être enregistrée sur la demande de devis : elle attend toujours sa décision.
        if (d.AnnuleeAvantDecision) d.Retablir();
    }, ct);

    public Task ValiderAsync(DemandeDevisPlanning demande, Guid projetId, PersonneAffectee ingenieurDevis, DateOnly? dateLimite, string par, CancellationToken ct = default) =>
        AgirAsync(demande, d => d.ValiderDemandeDevis(projetId, ingenieurDevis.Id, ingenieurDevis.Nom, dateLimite, par), ct);

    public Task AnnulerAsync(DemandeDevisPlanning demande, string motif, string par, CancellationToken ct = default) =>
        AgirAsync(demande, d => { if (d.AttendDecision) d.Annuler(motif, par); }, ct);

    private async Task AgirAsync(DemandeDevisPlanning source, Action<DemandePlanning> appliquer, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.VerrouillerDemandeDevisAsync(source.Id, ct);
        var d = await db.DemandesPlanning.Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.DemandeDevisId == source.Id, ct);
        var nouvelle = d is null;
        if (d is null)
        {
            d = new DemandePlanning { DemandeDevisId = source.Id, DateEntree = HeureMaroc.Jour(source.CreeLe) };
            db.DemandesPlanning.Add(d);
        }
        Recopier(d, source);
        var ingenieurs = d.Ingenieurs.ToList();
        appliquer(d);
        // Un ingénieur ajouté à une ligne déjà suivie porte sa clé : EF le prendrait pour une modification.
        foreach (var i in d.Ingenieurs.Except(ingenieurs)) db.Entry(i).State = EntityState.Added;
        db.ChangeTracker.DetectChanges();
        // Rien de changé (reprise d'une ligne à jour) : rien n'est annoncé aux écrans.
        if (!nouvelle && (db.Entry(d).State == EntityState.Modified || d.Ingenieurs.Except(ingenieurs).Any()))
        {
            d.Version++;
            d.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Copie servant à chercher, filtrer et dire qui voit la ligne ; l'affichage relit la demande de devis.</summary>
    private static void Recopier(DemandePlanning d, DemandeDevisPlanning s)
    {
        d.DemandeDevisCode = s.Code;
        d.Libelle = s.Libelle;
        d.Description = s.Note;
        d.Ville = s.Ville;
        d.Client = s.Client;
        (d.CommercialId, d.CommercialNom) = (s.CommercialId, s.CommercialNom);
        (d.CreeParId, d.CreePar) = (s.CreeParId, s.CreePar);
        // Devenue un projet, la ligne suit la société du projet.
        if (d.ProjetId is null) d.Entite = s.Entite;
    }
}
