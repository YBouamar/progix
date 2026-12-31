using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Qui voit quelle demande du planning (décidé le 2026-12-23) : le directeur, le chef de projet et l'ingénieur en chef (2026-12-24) voient tout,
/// un ingénieur celles où il est affecté, et chacun celles qu'il a créées ou dont il est le commercial.
/// </summary>
public class AccesPlanning(ProjetsDbContext db, IHabilitations habilitations)
{
    /// <summary>Annuler, rétablir, annuler un envoi : le chef de projet et le directeur.</summary>
    public static bool Dirige(ClaimsPrincipal user) => user.AUnRole(Policies.RolesDirection);

    /// <summary>Affecter les ingénieurs, fixer la date limite, voir toutes les demandes et recevoir leurs alertes : les mêmes et l'ingénieur en chef.</summary>
    public static bool Affecte(ClaimsPrincipal user) => user.AUnRole(Policies.RolesAffectationPlanning);

    /// <summary>Gérer les étiquettes et les poser sur les demandes ; les autres les voient seulement.</summary>
    public static bool Etiquette(ClaimsPrincipal user) => user.AUnRole(Policies.RolesEtiquettesPlanning);

    /// <summary>Commencer, envoyer, transformer : l'ingénieur affecté, le chef de projet et le directeur.</summary>
    public static bool Travaille(ClaimsPrincipal user, DemandePlanning d) => Dirige(user) || d.Ingenieurs.Any(i => i.UserId == user.UserId());

    public Task<int> NiveauAsync(ClaimsPrincipal user, CancellationToken ct = default) => habilitations.NiveauAsync(user, Habilitations.Planning, ct);

    public IQueryable<DemandePlanning> Visibles(ClaimsPrincipal user)
    {
        if (Affecte(user)) return db.DemandesPlanning;
        var moi = user.UserId();
        return db.DemandesPlanning.Where(d => d.CreeParId == moi || d.CommercialId == moi || d.Ingenieurs.Any(i => i.UserId == moi));
    }

    public async Task<bool> VoitAsync(ClaimsPrincipal user, Guid demandeId, CancellationToken ct = default) =>
        await NiveauAsync(user, ct) >= Habilitations.Lecture && await Visibles(user).AnyAsync(d => d.Id == demandeId, ct);
}

/// <summary>Fichiers d'une demande : déposés par qui la voit et écrit dans le planning, jusqu'à ce qu'elle devienne un projet.</summary>
public class FichiersDemande(ProjetsDbContext db, AccesPlanning acces) : IContexteFichiers
{
    public string Contexte => DemandePlanning.Contexte;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;
    public Task<bool> VisibleAsync(ClaimsPrincipal user, Guid cibleId, CancellationToken ct = default) => acces.VoitAsync(user, cibleId, ct);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var d = await db.DemandesPlanning.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        return d is null ? "Demande introuvable."
            : d.ProjetId is not null ? "Cette demande est devenue un projet : ses fichiers se déposent dans l'onglet Documents du projet."
            : d.Etat == EtatsDemande.Annulee ? "Une demande annulée est en lecture seule." : null;
    }

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await RefusAsync(cibleId, categorie, ct)
        ?? (await acces.NiveauAsync(user, ct) >= Habilitations.Ecriture ? null : Habilitations.Refus(Habilitations.Planning, Habilitations.Lecture));
}
