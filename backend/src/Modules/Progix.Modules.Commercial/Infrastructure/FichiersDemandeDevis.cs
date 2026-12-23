using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Plans donnés par le client pour une demande de devis (décidée le 2026-12-14). Déposent et retirent, tant que la demande est en attente :
/// son commercial et la personne qui l'a créée, qui a les demandes de devis en modification (un technico-commercial seulement pour les siennes),
/// et qui décide des demandes. À la validation, les plans sont copiés dans les documents du projet créé.
/// </summary>
public class FichiersDemandeDevis(CommercialDbContext db) : IContexteFichiers
{
    public const string Nom = IPlanningDemandesDevis.ContexteFichiers;
    public string Contexte => Nom;
    public string? FamillePiece => EntitesPiecesCommercial.DemandesDevis;
    public IReadOnlyList<string> Categories => [];

    public bool PeutDeposer(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true;

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var d = await db.DemandesDevis.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (d is null) return "Demande de devis introuvable.";
        return d.Statut != StatutsDemandeDevis.EnAttente ? "Cette demande de devis est décidée : ses plans ne changent plus." : null;
    }

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (await RefusAsync(cibleId, categorie, ct) is { } refus) return refus;
        var d = await db.DemandesDevis.AsNoTracking().FirstAsync(x => x.Id == cibleId, ct);
        if (!user.VoitEntite(d.Entite)) return "Cette demande relève de l'autre société.";
        var moi = user.UserId();
        if (d.CommercialId == moi || d.CreeParId == moi || user.Peut(Droits.DemandesDevisDecision)) return null;
        if (!user.Peut(Droits.ComDemandesDevis, Droits.Modification) || user.SeulementAffectations()) return "Vous ne pouvez pas modifier les plans de cette demande.";
        return null;
    }
}
