using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projets créés avant le 2026-12-31 : seul le nom du créateur était gardé. Le compte est retrouvé quand un seul compte actif porte ce nom ;
/// sinon le projet reste sans créateur connu. Rejouable à chaque démarrage.
/// </summary>
public static class RepriseCreateurs
{
    public static async Task ExecuterAsync(ProjetsDbContext db, IUtilisateursLookup users, CancellationToken ct)
    {
        if (!await db.Projets.AnyAsync(p => p.CreeParId == null, ct)) return;
        foreach (var u in (await users.ActifsAsync(ct)).GroupBy(u => u.Nom).Where(g => g.Count() == 1).Select(g => g.First()))
            await db.Projets.Where(p => p.CreeParId == null && p.CreePar == u.Nom).ExecuteUpdateAsync(s => s.SetProperty(p => p.CreeParId, u.Id), ct);
    }
}
