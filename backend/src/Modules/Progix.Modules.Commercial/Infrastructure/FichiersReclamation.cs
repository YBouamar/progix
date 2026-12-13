using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Pièces jointes d'une réclamation (photos, courriers du client). Le dépôt se juge par réclamation et par personne (<see cref="RefusPourAsync"/>),
/// pas par fonction : le responsable désigné dépose sans avoir aucun droit commercial (décision D17). Une réclamation clôturée est figée.
/// </summary>
public class FichiersReclamation(CommercialDbContext db) : IContexteFichiers
{
    public const string Nom = "commercial_reclamation";
    public string Contexte => Nom;
    public string? FamillePiece => EntitesPiecesCommercial.Reclamations;
    public IReadOnlyList<string> Categories => [];

    /// <summary>Tout compte connecté passe ce premier contrôle ; la réclamation et la personne tranchent ensuite.</summary>
    public bool PeutDeposer(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true;

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var r = await db.Reclamations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (r is null) return "Réclamation introuvable.";
        return r.Etape == EtapesReclamation.Cloturee ? "Cette réclamation est clôturée." : null;
    }

    /// <summary>
    /// Peuvent déposer et supprimer : le responsable désigné, la personne qui a enregistré la réclamation, la Qualité, et les personnes qui saisissent
    /// les réclamations (un technico-commercial limité à son portefeuille seulement pour ses clients), dans la société de la réclamation.
    /// </summary>
    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (await RefusAsync(cibleId, categorie, ct) is { } refus) return refus;
        var r = await db.Reclamations.AsNoTracking().FirstAsync(x => x.Id == cibleId, ct);
        var moi = user.UserId();
        if (!user.VoitEntite(r.Entite)) return "Cette réclamation relève de l'autre société.";
        if (r.ResponsableId == moi || r.EnregistreeParId == moi || user.Peut(Droits.ComReclamationsQualite)) return null;
        if (!user.Peut(Droits.ComReclamations, Droits.Modification)) return "Vous n'avez pas accès à cette réclamation.";
        if (user.SeulementAffectations() && !await db.Conditions.AnyAsync(c => c.CommercialId == moi && c.FicheId == r.FicheId, ct))
            return "Ce client ne fait pas partie de votre portefeuille.";
        return null;
    }
}
