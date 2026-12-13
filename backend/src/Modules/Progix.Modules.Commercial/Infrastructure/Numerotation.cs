namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Numéros du module, côté serveur, par type, société et année : AFF-00001-2026, RCL-00001-2026.</summary>
public class NumerotationCommercial(CommercialDbContext db)
{
    public async Task<string> ProchainAsync(string type, string entite, int annee, CancellationToken ct = default) =>
        $"{type}-{await db.NumeroSuivantAsync($"{type}:{entite}:{annee}", ct):00000}-{annee}";
}
