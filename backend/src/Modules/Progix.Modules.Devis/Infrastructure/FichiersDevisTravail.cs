using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// « Dossier Phase Devis » : documents de travail internes d'un devis (notes de calcul, échanges, pièces intermédiaires).
/// Ils ne partent jamais chez le client : absents du dossier ZIP. Déposés et retirés à tout état du devis, par ceux qui modifient les devis.
/// </summary>
public class FichiersDevisTravail(DevisDbContext db) : IContexteFichiers
{
    public string Contexte => IDevisDocuments.ContexteTravail;
    public string? FamillePiece => "devis";
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => Endpoints.DevisEtatsEndpoints.PeutEcrire(user);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await db.Devis.AnyAsync(x => x.Id == cibleId, ct) ? null : "Devis introuvable.";
}
