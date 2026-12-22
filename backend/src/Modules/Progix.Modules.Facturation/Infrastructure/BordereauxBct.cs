using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Bordereaux d'envoi des plans au bureau de contrôle, lus par le module Projets pour suivre les envois dalle par dalle.</summary>
public class BordereauxBct(FacturationDbContext db) : IBordereauxBct
{
    public async Task<IReadOnlyList<BordereauBct>> ParProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
        projetIds.Count == 0 ? [] : (await db.Courriers.AsNoTracking().Where(c => c.Type == TypesCourrier.BordereauBct && projetIds.Contains(c.ProjetId)).OrderBy(c => c.CreatedAt).ToListAsync(ct)).Select(Resume).ToList();

    public async Task<BordereauBct?> TrouverAsync(Guid id, CancellationToken ct = default) =>
        await db.Courriers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.Type == TypesCourrier.BordereauBct, ct) is { } c ? Resume(c) : null;

    private static BordereauBct Resume(Courrier c) => new(c.Id, c.ProjetId, c.Numero, c.DateCourrier, c.Jeton is not null, c.Annule,
        c.Lignes.Where(l => l.DalleId is not null).Select(l => new PlanBordereau(l.DalleId!.Value, l.Reference ?? "")).DistinctBy(p => p.DalleId).ToList());
}
