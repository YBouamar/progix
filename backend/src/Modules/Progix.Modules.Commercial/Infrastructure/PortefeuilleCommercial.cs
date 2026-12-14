using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Portefeuille d'un commercial pour les autres modules : partenaires des fiches rattachées dont il est titulaire, par société
/// (mêmes conditions que <see cref="Application.Perimetre.FichesDuPortefeuille"/>). Sert au périmètre des projets d'un technico-commercial (2026-12-14).
/// </summary>
public class PortefeuilleCommercial(CommercialDbContext db) : IPortefeuilleCommercial
{
    public async Task<IReadOnlyList<ClientDuPortefeuille>> ClientsAsync(Guid commercialId, CancellationToken ct = default) =>
        (await (from c in db.Conditions.AsNoTracking()
                join f in db.Fiches.AsNoTracking() on c.FicheId equals f.Id
                where c.CommercialId == commercialId && f.PartenaireId != null
                select new { PartenaireId = f.PartenaireId!.Value, c.Entite }).Distinct().ToListAsync(ct))
            .Select(x => new ClientDuPortefeuille(x.PartenaireId, x.Entite)).ToList();
}
