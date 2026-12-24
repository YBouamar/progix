using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Qui voit quelle demande du planning (décidé le 2026-12-23) : qui affecte les ingénieurs voit tout, un ingénieur les demandes où il est affecté,
/// et chacun celles qu'il a créées ou dont il est le commercial. Un compte limité à une société ne voit que les demandes de sa société ; sans société,
/// une demande ne lui est visible que s'il en est l'ingénieur, l'auteur ou le commercial.
/// </summary>
public class AccesPlanning(ProjetsDbContext db)
{
    public static bool Voit(ClaimsPrincipal user) => user.Peut(Droits.Planning);
    public static bool Ecrit(ClaimsPrincipal user) => user.Peut(Droits.Planning, Droits.Modification);

    /// <summary>Annuler, rétablir, annuler un envoi (à l'origine : chef de projet, et directeur par son accès complet).</summary>
    public static bool Dirige(ClaimsPrincipal user) => user.Peut(Droits.PlanningAffectation);

    /// <summary>Affecter les ingénieurs, fixer la date limite, voir toutes les demandes et recevoir leurs alertes : les mêmes et l'ingénieur en chef (2026-12-24).</summary>
    public static bool Affecte(ClaimsPrincipal user) => Dirige(user) || user.Peut(Droits.PlanningIngenieurs);

    /// <summary>Commencer, envoyer, transformer : un ingénieur affecté, ou qui dirige le planning.</summary>
    public static bool Travaille(ClaimsPrincipal user, DemandePlanning d) => Dirige(user) || d.Ingenieurs.Any(i => i.UserId == user.UserId());

    public IQueryable<DemandePlanning> Visibles(ClaimsPrincipal user)
    {
        var moi = user.UserId();
        var q = db.DemandesPlanning.AsQueryable();
        if (user.EntiteImposee() is { } entite)
            q = q.Where(d => d.Entite == entite || (d.Entite == null && (d.CreeParId == moi || d.CommercialId == moi || d.Ingenieurs.Any(i => i.UserId == moi))));
        return Affecte(user) ? q : q.Where(d => d.CreeParId == moi || d.CommercialId == moi || d.Ingenieurs.Any(i => i.UserId == moi));
    }

    public async Task<bool> VoitAsync(ClaimsPrincipal user, Guid demandeId, CancellationToken ct = default) =>
        Voit(user) && await Visibles(user).AnyAsync(d => d.Id == demandeId, ct);
}

/// <summary>Fichiers d'une demande : déposés par qui la voit et écrit dans le planning, jusqu'à ce qu'elle devienne un projet.</summary>
public class FichiersDemande(ProjetsDbContext db, AccesPlanning acces) : IContexteFichiers
{
    public string Contexte => DemandePlanning.Contexte;
    public string? FamillePiece => "planning";
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;
    public Task<bool> VisibleAsync(ClaimsPrincipal user, Guid cibleId, CancellationToken ct = default) => acces.VoitAsync(user, cibleId, ct);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var d = await db.DemandesPlanning.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        return d is null ? "Demande introuvable."
            : d.DemandeDevisId is not null ? $"Les plans de la demande de devis {d.DemandeDevisCode} se déposent sur son écran, puis dans l'onglet Documents du projet."
            : d.ProjetId is not null ? "Cette demande est devenue un projet : ses fichiers se déposent dans l'onglet Documents du projet."
            : d.Etat == EtatsDemande.Annulee ? "Une demande annulée est en lecture seule." : null;
    }

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await RefusAsync(cibleId, categorie, ct)
        ?? (AccesPlanning.Ecrit(user) ? null : ControleDroits.Refus(Droits.Planning, user.Niveau(Droits.Planning), Droits.Modification));
}
