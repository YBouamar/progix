using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Même règle que le contrôle des habilitations sur la fiche d'un projet et le suivi de chantier.</summary>
public class ProjetsConsultables(ProjetsDbContext db, IHabilitations habilitations) : IProjetsConsultables
{
    private async Task<IQueryable<Projet>> VisiblesAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        var projets = db.Projets.AsNoTracking().Where(p => !p.Supprime);
        if (await habilitations.NiveauAsync(user, Habilitations.Projets, ct) >= Habilitations.Lecture) return projets;
        if (await habilitations.NiveauAsync(user, Habilitations.Chantier, ct) < Habilitations.Lecture) return projets.Where(_ => false);
        // Restriction, et non droit : le directeur, qui a toujours le menu Projets, n'arrive pas ici.
        if (!user.IsInRole(Roles.ChefChantier) && !user.IsInRole(Roles.ChefRegion)) return projets;
        var siens = PerimetreChantier.Projets(db, user.UserId());
        return projets.Where(p => siens.Contains(p.Id));
    }

    public async Task<IReadOnlySet<Guid>> ParmiAsync(ClaimsPrincipal user, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new HashSet<Guid>() : (await (await VisiblesAsync(user, ct)).Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlyList<ProjetChoix>> ChercherAsync(ClaimsPrincipal user, string? texte, int max, CancellationToken ct = default)
    {
        var projets = await VisiblesAsync(user, ct);
        if (!string.IsNullOrWhiteSpace(texte))
        {
            var like = $"%{texte.Trim()}%";
            projets = projets.Where(p => EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Libelle, like));
        }
        return await projets.OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.CreatedAt).Take(max).Select(p => new ProjetChoix(p.Id, p.Code, p.Libelle)).ToListAsync(ct);
    }
}
