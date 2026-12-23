using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Société d'une dalle, d'un dossier d'exécution ou d'une commande usine ouverts hors du chemin de leur projet
/// (étude, exécution, pose, fiches de chantier, logistique) : celle du projet.
/// </summary>
public class EntitesPiecesProjets(ProjetsDbContext db) : IEntitesPieces
{
    /// <summary>Cibles de fichiers déposés sans chemin propre : étape d'activité d'une zone, rapport d'écrasement, rapport du bureau de contrôle.</summary>
    public const string EtapeZone = "cible:etape-zone", RapportEcrasement = "cible:rapport-ecrasement", RapportBct = "cible:rapport-bct";

    public Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default) => famille switch
    {
        "dalles" or "etudes" or "execution" or "chantier/zones" => (
            from d in db.Dalles.AsNoTracking() join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where d.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        "execution/dossiers" => (
            from v in db.VersionsPlans.AsNoTracking() join d in db.Dalles.AsNoTracking() on v.DalleId equals d.Id join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where v.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        "logistique/commandes" => (
            from c in db.CommandesUsine.AsNoTracking() join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where c.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        EtapeZone => (
            from ez in db.EtapesZone.AsNoTracking() join d in db.Dalles.AsNoTracking() on ez.DalleId equals d.Id join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where ez.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        RapportEcrasement => (
            from r in db.RapportsEcrasement.AsNoTracking() join d in db.Dalles.AsNoTracking() on r.DalleId equals d.Id join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where r.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        RapportBct => (
            from e in db.EnvoisBct.AsNoTracking() join d in db.Dalles.AsNoTracking() on e.DalleId equals d.Id join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
            where e.Id == id select (string?)p.Entite).FirstOrDefaultAsync(ct),
        "planning" => db.DemandesPlanning.AsNoTracking().Where(d => d.Id == id).Select(d => d.Entite).FirstOrDefaultAsync(ct),
        "chantier/projets" => db.Projets.AsNoTracking().Where(p => p.Id == id).Select(p => (string?)p.Entite).FirstOrDefaultAsync(ct),
        _ => Task.FromResult<string?>(null),
    };
}
