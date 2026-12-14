using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Couleur de chaque société, lue dans sa fiche (table des entités).</summary>
public class ThemesEntitesFacturation(FacturationDbContext db) : IThemesEntites
{
    public async Task<ThemeEntite> ThemeAsync(string entite, CancellationToken ct = default)
    {
        var code = await db.Entites.AsNoTracking().Where(e => e.Code == entite).Select(e => e.Theme).FirstOrDefaultAsync(ct);
        return ThemesEntite.Pour(code, entite);
    }
}
