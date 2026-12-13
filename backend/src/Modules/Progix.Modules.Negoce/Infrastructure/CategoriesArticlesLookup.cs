using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Infrastructure;

/// <summary>Catégories d'articles lues par l'activité commerciale (produit d'intérêt rattaché à une catégorie).</summary>
public class CategoriesArticlesLookup(NegoceDbContext db) : ICategoriesArticlesLookup
{
    public async Task<IReadOnlyList<CategorieArticleResume>> CategoriesAsync(CancellationToken ct = default) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Ordre).ThenBy(c => c.Libelle)
            .Select(c => new CategorieArticleResume(c.Id, c.Libelle, c.Actif)).ToListAsync(ct);
}
