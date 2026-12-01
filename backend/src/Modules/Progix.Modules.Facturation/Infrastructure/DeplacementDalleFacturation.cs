using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Dalle extraite vers un nouveau projet : ses dépenses la suivent (projet, code, entité, référence de la dalle).</summary>
public class DeplacementDalleFacturation(FacturationDbContext db) : IDeplacementDalle
{
    public async Task DeplacerAsync(Guid dalleId, ProjetResume nouveau, string par, CancellationToken ct = default)
    {
        var depenses = await db.Depenses.Where(x => x.DalleId == dalleId).ToListAsync(ct);
        if (depenses.Count == 0) return;
        var reference = nouveau.Dalles.FirstOrDefault(d => d.Id == dalleId)?.Reference;
        foreach (var x in depenses)
        {
            x.ProjetId = nouveau.Id; x.ProjetCode = nouveau.Code; x.Entite = nouveau.Entite;
            if (reference is not null) x.DalleReference = reference;
        }
        await db.SaveChangesAsync(ct);
    }
}
