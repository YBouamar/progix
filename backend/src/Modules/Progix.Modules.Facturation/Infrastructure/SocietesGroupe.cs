using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Identité des entités pour les fiches « société du groupe » des autres modules.</summary>
public class SocietesGroupe(FacturationDbContext db) : ISocietesGroupe
{
    public async Task<IReadOnlyList<IdentiteSociete>> IdentitesAsync(CancellationToken ct = default) =>
        (await db.Entites.AsNoTracking().OrderBy(e => e.Code).ToListAsync(ct)).Select(Identite).ToList();

    public static IdentiteSociete Identite(ParametresEntite e) =>
        new(e.Code, e.RaisonSociale, e.Siege, e.Ville, e.Telephone, e.Email, e.Ice, e.IdentifiantFiscal, e.Rc, e.Patente);
}
