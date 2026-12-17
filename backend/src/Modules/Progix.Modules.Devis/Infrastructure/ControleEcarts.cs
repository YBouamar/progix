using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Comparaison du devis validé à l'exécution d'un projet de post-tension (décidé le 2026-12-17) et relevé de ses écarts :
/// appelée à la lecture de la comparaison, à chaque enregistrement de la pré-exécution et après chaque écriture sur une commande usine.
/// </summary>
public class ControleEcarts(DevisDbContext db, IProjetsLookup projets) : IControleEcarts
{
    public record Resultat(ProjetResume Projet, DevisEntete Devis, PreExecution? Pre, ComparaisonProjet Comparaison, List<EcartExecution> Ecarts);

    /// <summary>Compare et enregistre les écarts. Null sans projet de post-tension ou sans devis validé.</summary>
    public async Task<Resultat?> ComparerAsync(Guid projetId, CancellationToken ct = default)
    {
        var projet = await projets.ProjetAsync(projetId, avecDalles: true, ct);
        if (projet is null || projet.HorsPostTension) return null;
        var devis = await PreExecutionEndpoints.DevisValideAsync(db, projetId);
        if (devis is null) return null;
        var pre = await db.PreExecutions.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.ProjetId == projetId, ct);
        // Pré-exécution en cours : la grille suit les dalles du projet, comme à son affichage.
        if (pre is { Etat: EtatsPreExecution.EnCours }) { PreExecutions.Synchroniser(pre, projet.Dalles); PreExecutions.Recalculer(pre); }
        var comparaison = ComparaisonExecution.Comparer(devis, pre, projet.Dalles);
        var existants = await db.EcartsExecution.Where(e => e.ProjetId == projetId).ToListAsync(ct);
        // Un projet supprimé ne relève plus rien : ses écarts restent tels quels.
        if (!projet.Supprime)
        {
            var nouveaux = ComparaisonExecution.Relever(projetId, existants, ComparaisonExecution.Ecarts(comparaison), DateTime.UtcNow);
            db.EcartsExecution.AddRange(nouveaux);
            existants.AddRange(nouveaux);
            await db.SaveChangesAsync(ct);
        }
        return new Resultat(projet, devis, pre, comparaison, existants);
    }

    public async Task SynchroniserAsync(Guid projetId, CancellationToken ct = default) => await ComparerAsync(projetId, ct);
}
