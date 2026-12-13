using Microsoft.Extensions.Logging;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Avancement des affaires poussé par Devis et Négoce. Lot 0 : l'appel est seulement journalisé. Le lot 6 (affaires) y recalcule l'affaire liée
/// d'après les pièces, la lecture restant la source de vérité (réserve L10, décision D4).
/// </summary>
public class SuiviAffaires(ILogger<SuiviAffaires> logger) : ISuiviAffaires
{
    public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default)
    {
        logger.LogDebug("Pièce {Type} {Piece} : {Evenement}.", evenement.Type, evenement.PieceId, evenement.Evenement);
        return Task.CompletedTask;
    }
}
