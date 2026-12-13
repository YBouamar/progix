using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Tâche de fond hebdomadaire (lundi 5 h, <c>commercial-photo-balance</c>) : photo de la balance âgée du jour, par client et par société
/// (décision D14), pour comparer dans le temps ce qu'aucun module ne sait recalculer à une date passée (réserve B4). Chaque ligne garde le
/// titulaire du client chez la société à la date de la photo. Une photo reprise le même jour remplace la précédente.
/// </summary>
public class PhotoBalanceHebdo(CommercialDbContext db, IEnumerable<ICreancesClients> sources, IPartenairesLookup partenaires, ILogger<PhotoBalanceHebdo> journal)
{
    public async Task ExecuterAsync()
    {
        var n = await PrendreAsync(DateOnly.FromDateTime(DateTime.UtcNow));
        journal.LogInformation("Photo de la balance âgée : {Nombre} lignes enregistrées.", n);
    }

    /// <summary>Enregistre la balance du jour (les deux sociétés) sous la date donnée ; rend le nombre de lignes.</summary>
    public async Task<int> PrendreAsync(DateOnly date, CancellationToken ct = default)
    {
        var balance = new BalanceAgee(db, sources, partenaires);
        var situation = await balance.LireAsync(null, date, ct);
        var lignes = situation.Lignes.Where(l => l.Solde.Total > 0).ToList();
        var conditions = await balance.ConditionsAsync(lignes.Select(l => l.PartenaireId), ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.PhotosBalance.Where(p => p.DateSituation == date).ExecuteDeleteAsync(ct);
        foreach (var l in lignes)
        {
            var s = l.Solde;
            db.PhotosBalance.Add(new PhotoBalance
            {
                DateSituation = date, Entite = l.Entite, PartenaireId = l.PartenaireId, CommercialId = conditions.GetValueOrDefault((l.PartenaireId, l.Entite))?.CommercialId,
                Moins20j = s.Tranches[0], De20a40j = s.Tranches[1], De40a60j = s.Tranches[2], De60a90j = s.Tranches[3], De90a120j = s.Tranches[4],
                De120a180j = s.Tranches[5], Plus180j = s.Tranches[6], Echu = s.Echu, DontImpayes = s.DontImpayes, DontEffets = s.DontEffets,
                BlNonFactures = s.BlNonFactures, Total = s.Total,
            });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return lignes.Count;
    }
}
