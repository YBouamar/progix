using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Devis des projets liés à une affaire (activité commerciale, lot 4, source « projets ») : toutes les versions, avec leur état lu, leur
/// montant (net HT et TTC) et leurs dates d'envoi et de validation. C'est ce que le technico-commercial voit du devis de ses affaires
/// (décision D8 : numéro, état, montant), sans le menu Devis. Les projets d'une fiche « société du groupe » (cession) sont exclus (décision D18).
/// </summary>
public class PiecesAffaireDevis(DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires) : IPiecesAffaire
{
    public string Source => SourcesPieces.Projets;

    public async Task<IReadOnlyList<PieceAffaire>> PiecesAsync(IReadOnlyCollection<Guid> cibles, CancellationToken ct = default)
    {
        var ids = cibles.Distinct().ToList();
        if (ids.Count == 0) return [];
        var devis = await db.Devis.AsNoTracking().Where(d => ids.Contains(d.ProjetId))
            .OrderBy(d => d.ProjetId).ThenBy(d => d.Numero).ThenBy(d => d.Version).ToListAsync(ct);
        if (devis.Count == 0) return [];

        // Le client est celui du projet, lu à jour : un changement de client du projet se voit aussitôt.
        var resumes = await projets.ProjetsAsync(devis.Select(d => d.ProjetId), ct);
        var fiches = await partenaires.FichesAsync(resumes.Values.Select(p => p.ClientId), ct);
        var aujourdhui = DateOnly.FromDateTime(DateTime.UtcNow);
        return devis
            .Where(d => resumes.TryGetValue(d.ProjetId, out var p) && fiches.GetValueOrDefault(p.ClientId)?.EntiteGroupe is null)
            .Select(d => new PieceAffaire(Source, TypesPiece.Devis, d.Id, d.ProjetId, d.Numero, d.Version, SuiviCommercialDevis.EtatLu(d, aujourdhui), d.Entite,
                resumes[d.ProjetId].ClientId, d.NetHT, d.TotalTTC, d.EnvoyeLe, d.ValideLe))
            .ToList();
    }
}

/// <summary>
/// Appel de <see cref="ISuiviAffaires"/> après l'enregistrement d'un changement d'état de devis. Une panne de l'activité commerciale
/// n'interrompt jamais l'action sur le devis : l'erreur est journalisée et la lecture des pièces rattrape l'affaire (recalcul à l'ouverture
/// et chaque nuit, réserve L10).
/// </summary>
public sealed class SuiviAffairesDevis(IEnumerable<ISuiviAffaires> suivis, ILogger<SuiviAffairesDevis> journal)
{
    public async Task SignalerAsync(IEnumerable<EvenementPiece> evenements)
    {
        foreach (var e in evenements)
            foreach (var s in suivis)
            {
                try
                {
                    // Jeton neutre : l'abandon de la requête par le navigateur ne doit pas couper l'avis, le devis étant déjà enregistré.
                    await s.PieceChangeeAsync(e, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    journal.LogWarning(ex, "Suivi des affaires en échec pour le devis {Devis} ({Evenement}) : l'affaire sera recalculée à la lecture.", e.PieceId, e.Evenement);
                }
            }
    }

    public Task SignalerAsync(params EvenementPiece[] evenements) => SignalerAsync((IEnumerable<EvenementPiece>)evenements);
}
