using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Tâche de fond quotidienne (2 h) :
/// <list type="bullet">
/// <item>recalcul du statut des affaires d'après leurs pièces liées (lot 6, la lecture fait foi : rattrape les avis manqués, un projet supprimé
/// ou restauré, un bon de vente annulé) ;</item>
/// <item>passage client des fiches à la première facture (décision D3), pour les fiches que personne n'ouvre ;</item>
/// <item>purge des anciens avis (lot 0).</item>
/// </list>
/// Chaque partie est indépendante : l'échec de l'une est journalisé et n'empêche pas les suivantes.
/// </summary>
public class RecalculAffaires(ServiceAvis avis, CommercialDbContext db, IServiceProvider services, IPartenairesEcriture ecriture, IPartenairesLookup partenaires,
    IEnumerable<IChiffreAffairesClients> chiffres, ILogger<RecalculAffaires> journal)
{
    /// <summary>Taille des paquets d'affaires recalculées ensemble.</summary>
    private const int Paquet = 200;

    public async Task ExecuterAsync()
    {
        try { await RecalculerAffairesAsync(); }
        catch (Exception e) { journal.LogError(e, "Recalcul nocturne des affaires en échec."); }
        try { await PasserClientsAsync(); }
        catch (Exception e) { journal.LogError(e, "Passage client des fiches à la première facture en échec."); }
        await avis.PurgerAsync();
    }

    /// <summary>Recalcule les affaires non ratées qui ont au moins un lien ; rend le nombre d'affaires dont le statut a changé.</summary>
    public async Task<int> RecalculerAffairesAsync(CancellationToken ct = default)
    {
        var avecLiens = db.Liens.Select(l => l.AffaireId);
        var ids = await db.Affaires.Where(a => a.Statut != StatutsAffaire.Ratee && avecLiens.Contains(a.Id)).OrderBy(a => a.CreatedAt).Select(a => a.Id).ToListAsync(ct);
        var changements = 0;
        foreach (var paquet in ids.Chunk(Paquet))
        {
            var affaires = await db.Affaires.Where(a => paquet.Contains(a.Id)).ToListAsync(ct);
            changements += await PiecesAffaires.Creer(services).RecalculerAsync(affaires, ct: ct);
            db.ChangeTracker.Clear();
        }
        return changements;
    }

    /// <summary>D3 : les fiches encore prospects dont le partenaire a déjà une facture passent client ; rend le nombre de passages.</summary>
    public async Task<int> PasserClientsAsync(CancellationToken ct = default)
    {
        var fiches = await db.Fiches.Where(f => f.Statut == StatutsTiers.Prospect && f.PartenaireId != null).ToListAsync(ct);
        if (fiches.Count == 0) return 0;
        var n = await new Rattachement(db, ecriture, partenaires, chiffres).VerifierFacturesAsync(fiches, ct);
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }
}
