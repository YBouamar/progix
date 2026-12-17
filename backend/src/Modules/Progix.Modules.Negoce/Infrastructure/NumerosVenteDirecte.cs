using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Infrastructure;

/// <summary>Numéros des factures et avoirs de vente directe d'une société, pour l'unicité d'un numéro saisi à la main en post-tension.</summary>
public class NumerosVenteDirecte(NegoceDbContext db) : INumerosVenteDirecte
{
    public Task<bool> UtiliseAsync(string type, string entite, string numero, CancellationToken ct = default)
    {
        var typeVente = type == TypesNumero.Avoir ? TypesVente.Avoir : TypesVente.Facture;
        var n = numero.Trim().ToLower();
        return db.Documents.AsNoTracking().AnyAsync(x => x.Type == typeVente && x.Entite == entite && x.Numero.ToLower() == n, ct);
    }
}
