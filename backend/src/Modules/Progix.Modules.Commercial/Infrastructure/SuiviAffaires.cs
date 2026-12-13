using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Avancement des affaires poussé par Devis et Négoce (lot 6). L'avis n'est qu'un accélérateur (réserve L10) : il désigne les affaires liées
/// à la pièce, que <see cref="PiecesAffaires"/> recalcule d'après la lecture de leurs pièces (décision D4). Un devis rejeté d'office par la
/// validation d'un autre ne produit rien (la validation suit). Une panne est journalisée et n'interrompt jamais l'appelant.
/// Les dépendances se lisent à l'appel (<see cref="IServiceProvider"/>) : les modules qui appellent ce service sont aussi ceux qu'il lit.
/// </summary>
public class SuiviAffaires(CommercialDbContext db, IServiceProvider services, ILogger<SuiviAffaires> logger) : ISuiviAffaires
{
    public async Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default)
    {
        logger.LogDebug("Pièce {Type} {Piece} : {Evenement}.", evenement.Type, evenement.PieceId, evenement.Evenement);
        if (evenement.RejetDOffice) return;
        try
        {
            var ids = await AffairesConcerneesAsync(db, evenement, ct);
            if (ids.Count == 0) return;
            var affaires = await db.Affaires.Where(a => ids.Contains(a.Id) && a.Statut != StatutsAffaire.Ratee).ToListAsync(ct);
            if (affaires.Count == 0) return;
            await PiecesAffaires.Creer(services).RecalculerAsync(affaires, evenement.PieceId, evenement.Evenement, ct);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Recalcul des affaires en échec pour {Type} {Piece} ({Evenement}).", evenement.Type, evenement.PieceId, evenement.Evenement);
        }
    }

    /// <summary>
    /// Affaires liées à la pièce de l'avis : source « projets », le projet (cible) ; source « negoce », le devis ou la commande de vente,
    /// ou le devis d'origine d'une commande (cible).
    /// </summary>
    internal static async Task<List<Guid>> AffairesConcerneesAsync(CommercialDbContext db, EvenementPiece e, CancellationToken ct)
    {
        var cles = new List<Guid> { e.PieceId };
        if (e.CibleId is { } c) cles.Add(c);
        string[] types = e.Source == SourcesPieces.Projets ? [TypesPiece.Projet] : [TypesPiece.DevisVente, TypesPiece.CommandeVente];
        return await db.Liens.AsNoTracking().Where(l => types.Contains(l.Type) && cles.Contains(l.CibleId)).Select(l => l.AffaireId).Distinct().ToListAsync(ct);
    }
}
