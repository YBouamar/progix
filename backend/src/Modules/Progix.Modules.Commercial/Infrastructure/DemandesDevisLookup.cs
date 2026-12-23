using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Demandes de devis lues par le planning (décidé le 2026-12-23) : le nom du client est celui de sa fiche commerciale, à jour.</summary>
public class DemandesDevisLookup(CommercialDbContext db) : IDemandesDevisLookup
{
    public async Task<IReadOnlyDictionary<Guid, DemandeDevisPlanning>> DemandesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        (await Vue(db, db.DemandesDevis.Where(d => ids.Contains(d.Id))).ToListAsync(ct)).ToDictionary(d => d.Id);

    internal static IQueryable<DemandeDevisPlanning> Vue(CommercialDbContext db, IQueryable<DemandeDevis> demandes) =>
        demandes.AsNoTracking().Select(d => new DemandeDevisPlanning(d.Id, d.Code, d.Entite, d.Libelle,
            db.Fiches.Where(f => f.Id == d.FicheId).Select(f => f.RaisonSociale).FirstOrDefault() ?? "", d.Ville, d.Note,
            d.CommercialId, d.CommercialNom, d.CreeParId, d.CreeParNom, d.CreatedAt));
}
