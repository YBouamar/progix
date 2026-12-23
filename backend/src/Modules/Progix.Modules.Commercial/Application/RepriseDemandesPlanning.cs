using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Demandes de devis en attente inscrites au planning (décidé le 2026-12-23) : au démarrage pour celles d'avant le planning, puis toutes les heures pour
/// une inscription manquée. Rejouable sans doublon. Les demandes déjà décidées ne sont pas reprises.
/// </summary>
public class RepriseDemandesPlanning(CommercialDbContext db, IPlanningDemandesDevis planning)
{
    public async Task ExecuterAsync()
    {
        foreach (var d in await DemandesDevisLookup.Vue(db, db.DemandesDevis.Where(d => d.Statut == StatutsDemandeDevis.EnAttente)).ToListAsync())
        {
            // Décidée depuis la lecture : la décision a déjà mis la ligne à jour.
            if (await db.DemandesDevis.AnyAsync(x => x.Id == d.Id && x.Statut == StatutsDemandeDevis.EnAttente)) await planning.EnregistrerAsync(d);
        }
    }
}
