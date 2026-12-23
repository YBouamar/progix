using Microsoft.EntityFrameworkCore;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Une seule décision à la fois par demande de devis : deux validations simultanées créeraient deux projets. Le verrou tient à la connexion et non à une
/// transaction, car la validation enregistre ses étapes une à une pour pouvoir reprendre.
/// </summary>
public sealed class VerrouDemandeDevis : IAsyncDisposable
{
    private readonly CommercialDbContext _db;
    private readonly string _cle;

    private VerrouDemandeDevis(CommercialDbContext db, string cle) => (_db, _cle) = (db, cle);

    /// <returns>Le verrou, ou null si une autre personne décide de cette demande en ce moment.</returns>
    public static async Task<VerrouDemandeDevis?> PrendreAsync(CommercialDbContext db, Guid demandeId)
    {
        var cle = $"demande-devis:{demandeId}";
        await db.Database.OpenConnectionAsync();
        if ((await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(hashtextextended({cle}, 0)) AS \"Value\"").ToListAsync())[0]) return new(db, cle);
        await db.Database.CloseConnectionAsync();
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock(hashtextextended({_cle}, 0))");
        await _db.Database.CloseConnectionAsync();
    }
}
