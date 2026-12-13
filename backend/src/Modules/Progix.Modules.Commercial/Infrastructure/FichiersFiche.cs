using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Pièces d'une fiche commerciale : dossier d'ouverture de compte, justificatifs d'une demande de plafond. Règles fines : lot 7.</summary>
public class FichiersFiche(CommercialDbContext db) : IContexteFichiers
{
    public const string Nom = "commercial_fiche";
    public const string OuvertureCompte = "ouverture_compte", Plafond = "plafond";
    public string Contexte => Nom;
    public IReadOnlyList<string> Categories => [OuvertureCompte, Plafond];
    public bool PeutDeposer(ClaimsPrincipal user) => user.Peut(Droits.ComTiers, Droits.Modification);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await db.Fiches.AsNoTracking().AnyAsync(x => x.Id == cibleId, ct) ? null : "Fiche commerciale introuvable.";
}
