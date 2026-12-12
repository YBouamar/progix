using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progix.SharedKernel;

namespace Progix.Modules.Fichiers.Infrastructure;

/// <summary>
/// Société de la cible d'un fichier déposé (comptes limités à une société, décidé le 2026-12-12).
/// Le contexte du fichier dit à quoi il est rattaché ; la société se lit par les contrats des autres modules
/// (<see cref="IProjetsLookup"/> pour un projet, <see cref="IEntitesPieces"/> pour une pièce), jamais dans leurs tables.
/// </summary>
public class EntitesFichiers(IServiceProvider services, IEnumerable<IContexteFichiers> contextes, IProjetsLookup projets)
{
    /// <summary>Société de la cible, ou null si la cible ne porte pas de société (le fichier reste alors visible de tous).</summary>
    public async Task<string?> EntiteAsync(string contexte, Guid cibleId, CancellationToken ct = default)
    {
        if (contextes.FirstOrDefault(c => c.Contexte == contexte)?.FamillePiece is not { } famille) return null;
        if (famille == IContexteFichiers.FamilleProjet) return (await projets.ProjetAsync(cibleId, ct: ct))?.Entite;
        foreach (var source in services.GetServices<IEntitesPieces>())
            if (source is not EntitesPiecesFichiers && await source.EntiteAsync(famille, cibleId, ct) is { } entite) return entite;
        return null;
    }
}

/// <summary>
/// Fichier ouvert par son identifiant (« /api/fichiers/{id}/contenu », suppression, envoi en morceaux) : société de sa cible.
/// Le contrôle des droits répond alors comme pour un fichier inexistant à une personne de l'autre société.
/// </summary>
public class EntitesPiecesFichiers(FichiersDbContext db, IServiceProvider services) : IEntitesPieces
{
    public async Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default)
    {
        if (famille is not ("fichiers" or "fichiers/envois")) return null;
        var f = await db.Fichiers.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Contexte, x.CibleId }).FirstOrDefaultAsync(ct);
        return f is null ? null : await services.GetRequiredService<EntitesFichiers>().EntiteAsync(f.Contexte, f.CibleId, ct);
    }
}
