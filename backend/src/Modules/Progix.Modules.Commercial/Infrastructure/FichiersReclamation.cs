using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Pièces jointes d'une réclamation (photos, courriers du client). Règles fines du dépôt : lot 8.</summary>
public class FichiersReclamation(CommercialDbContext db) : IContexteFichiers
{
    public const string Nom = "commercial_reclamation";
    public string Contexte => Nom;
    public string? FamillePiece => EntitesPiecesCommercial.Reclamations;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) =>
        user.Peut(Droits.ComReclamations, Droits.Modification) || user.Peut(Droits.ComReclamationsQualite);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var r = await db.Reclamations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (r is null) return "Réclamation introuvable.";
        return r.Etape == EtapesReclamation.Cloturee ? "Cette réclamation est clôturée." : null;
    }
}
