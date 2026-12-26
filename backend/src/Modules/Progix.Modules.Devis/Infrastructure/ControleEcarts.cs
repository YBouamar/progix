using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Comparaison du devis validé à la pré-exécution d'un projet (décidé le 2026-12-17) et relevé de ses écarts :
/// appelée à la lecture de la comparaison, à chaque enregistrement de la pré-exécution, après chaque écriture sur une dalle
/// (surface, ancrages, exports ADAPT, ajout, retrait) et après chaque validation, rejet ou nouvelle version d'un devis : elle tient tout au long du projet.
/// </summary>
public class ControleEcarts(DevisDbContext db, IProjetsLookup projets) : IControleEcarts, IDepassementsDevis
{
    public record Resultat(ProjetResume Projet, DevisEntete Devis, PreExecution? Pre, ComparaisonProjet Comparaison, List<EcartExecution> Ecarts, List<AccordDepassement> Accords);

    /// <summary>Devis validé le plus récent du projet, avec ses lignes.</summary>
    internal static Task<DevisEntete?> DevisValideAsync(DevisDbContext db, Guid projetId, CancellationToken ct = default) =>
        db.Devis.AsNoTracking().Include(d => d.Lignes).Where(d => d.ProjetId == projetId && d.Etat == EtatsDevis.Valide)
            .OrderByDescending(d => d.ValideLe).FirstOrDefaultAsync(ct);

    /// <summary>Compare et enregistre les écarts. Null sans projet ou sans devis validé.</summary>
    public async Task<Resultat?> ComparerAsync(Guid projetId, CancellationToken ct = default)
    {
        var projet = await projets.ProjetAsync(projetId, avecDalles: true, ct);
        if (projet is null) return null;
        var devis = await DevisValideAsync(db, projetId, ct);
        if (devis is null)
        {
            // Plus de devis validé (rejeté ou remplacé par une version non validée) : plus rien à comparer, les écarts relevés se ferment.
            if (!projet.Supprime)
            {
                var ouverts = await db.EcartsExecution.Where(e => e.ProjetId == projetId && e.Actif).ToListAsync(ct);
                foreach (var e in ouverts) { e.Actif = false; e.UpdatedAt = DateTime.UtcNow; }
                if (ouverts.Count > 0) await db.SaveChangesAsync(ct);
            }
            return null;
        }
        var (pre, comparaison) = await CalculerAsync(projet, devis, ct);
        var existants = await db.EcartsExecution.Where(e => e.ProjetId == projetId).ToListAsync(ct);
        // Un projet supprimé ne relève plus rien : ses écarts restent tels quels.
        if (!projet.Supprime)
        {
            var nouveaux = ComparaisonExecution.Relever(projetId, existants, ComparaisonExecution.Ecarts(comparaison), DateTime.UtcNow);
            db.EcartsExecution.AddRange(nouveaux);
            existants.AddRange(nouveaux);
            await db.SaveChangesAsync(ct);
        }
        return new Resultat(projet, devis, pre, comparaison, existants, await AccordsAsync(projetId, ct));
    }

    private async Task<(PreExecution? Pre, ComparaisonProjet Comparaison)> CalculerAsync(ProjetResume projet, DevisEntete devis, CancellationToken ct)
    {
        var pre = await db.PreExecutions.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.ProjetId == projet.Id, ct);
        return (pre, Comparer(projet.Dalles, devis, pre));
    }

    /// <summary>Pré-exécution en cours : la grille suit les dalles du projet, comme à son affichage.</summary>
    internal static ComparaisonProjet Comparer(IReadOnlyList<DalleResume> dalles, DevisEntete devis, PreExecution? pre)
    {
        if (pre is { Etat: EtatsPreExecution.EnCours }) { PreExecutions.Synchroniser(pre, dalles); PreExecutions.Recalculer(pre); }
        return ComparaisonExecution.Comparer(devis, pre, dalles);
    }

    private Task<List<AccordDepassement>> AccordsAsync(Guid projetId, CancellationToken ct) =>
        db.AccordsDepassement.AsNoTracking().Where(a => a.ProjetId == projetId).OrderBy(a => a.CreatedAt).ToListAsync(ct);

    /// <summary>Recalculé sur les données du moment, sans passer par les écarts relevés ni rien écrire.</summary>
    public async Task<IReadOnlySet<Guid>> AValiderAsync(Guid projetId, CancellationToken ct = default)
    {
        if (await DevisValideAsync(db, projetId, ct) is not { } devis || await projets.ProjetAsync(projetId, avecDalles: true, ct) is not { } projet) return new HashSet<Guid>();
        return Depassements.AValider((await CalculerAsync(projet, devis, ct)).Comparaison, await AccordsAsync(projetId, ct));
    }

    public async Task SynchroniserAsync(Guid projetId, CancellationToken ct = default) => await ComparerAsync(projetId, ct);
}
