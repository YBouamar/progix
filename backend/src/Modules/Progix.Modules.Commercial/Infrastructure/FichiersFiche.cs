using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Pièces d'une fiche commerciale : dossier d'ouverture de compte, justificatifs d'une demande de plafond (lot 7). Le dépôt se juge par fiche,
/// catégorie et personne (<see cref="RefusPourAsync"/>) :
/// <list type="bullet">
/// <item>qui écrit sur la fiche (droit « com_tiers » en modification, ou « com_prospects » pour un prospect) dépose, un technico-commercial
/// seulement sur les fiches de son portefeuille ;</item>
/// <item>qui traite une étape (validation, revue, saisie du code client, avis ou décision de plafond) dépose sur la catégorie de sa demande, sans
/// droit de modifier la fiche, tant qu'une demande de cette catégorie est en cours.</item>
/// </list>
/// </summary>
public class FichiersFiche(CommercialDbContext db) : IContexteFichiers
{
    public const string Nom = "commercial_fiche";
    public const string OuvertureCompte = "ouverture_compte", Plafond = "plafond";
    public string Contexte => Nom;
    public IReadOnlyList<string> Categories => [OuvertureCompte, Plafond];

    private static readonly string[] DroitsOuverture = [Droits.ComOuvertureValidation, Droits.ComOuvertureRevue, Droits.ComOuvertureSaisie];
    private static readonly string[] DroitsPlafond = [Droits.ComPlafondAvis, Droits.ComPlafondDecision];

    /// <summary>Premier contrôle, sans la fiche : qui écrit sur les fiches ou traite une étape de crédit. La fiche et la personne tranchent ensuite.</summary>
    public bool PeutDeposer(ClaimsPrincipal user) =>
        user.Peut(Droits.ComTiers, Droits.Modification) || user.Peut(Droits.ComProspects, Droits.Modification)
        || DroitsOuverture.Concat(DroitsPlafond).Any(c => user.Peut(c));

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await db.Fiches.AsNoTracking().AnyAsync(x => x.Id == cibleId, ct) ? null : "Fiche commerciale introuvable.";

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var f = await db.Fiches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (f is null) return "Fiche commerciale introuvable.";
        var moi = user.UserId();

        // Qui écrit sur la fiche : un technico-commercial reste dans son portefeuille.
        var ecrit = user.Peut(Droits.ComTiers, Droits.Modification) || (f.Statut == StatutsTiers.Prospect && user.Peut(Droits.ComProspects, Droits.Modification));
        if (ecrit && (!user.SeulementAffectations() || await db.Conditions.AnyAsync(c => c.CommercialId == moi && c.FicheId == cibleId, ct))) return null;

        // Qui traite une étape : seulement sur sa catégorie, et tant qu'une demande de cette catégorie est en cours (société visible par la personne).
        if (categorie == OuvertureCompte && DroitsOuverture.Any(c => user.Peut(c)))
        {
            var ouvertures = await db.Ouvertures.AsNoTracking().Where(o => o.FicheId == cibleId && CircuitOuverture.EtapesATraiter.Contains(o.Etape)).Select(o => o.Entite).ToListAsync(ct);
            if (ouvertures.Any(user.VoitEntite)) return null;
            return "Aucune demande d'ouverture de compte n'est en cours sur cette fiche.";
        }
        if (categorie == Plafond && DroitsPlafond.Any(c => user.Peut(c)))
        {
            var plafonds = await db.DemandesPlafond.AsNoTracking()
                .Where(d => d.FicheId == cibleId && (d.Statut == StatutsPlafond.AttenteDirecteurCommercial || d.Statut == StatutsPlafond.AttenteDirection)).Select(d => d.Entite).ToListAsync(ct);
            if (plafonds.Any(user.VoitEntite)) return null;
            return "Aucune demande de plafond n'est en cours sur cette fiche.";
        }
        return ecrit ? "Ce client ne fait pas partie de votre portefeuille." : "Vous ne pouvez pas déposer de pièce sur cette fiche.";
    }
}
