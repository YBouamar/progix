using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Demandes de devis qui portent un type de construction.</summary>
public class UsagesTypeConstructionCommercial(CommercialDbContext db) : IUsagesTypeConstruction
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(string code, CancellationToken ct = default)
    {
        var n = await db.DemandesDevis.CountAsync(d => d.TypeConstruction == code, ct);
        return n > 0 ? [new UsageReferentiel("demande(s) de devis", n)] : [];
    }
}

/// <summary>
/// Ce qui retient un commercial dans le module Commercial : affaires, clients dont il est titulaire (ou l'a été), demandes de devis, objectifs.
/// Sa place dans l'équipe commerciale (région, initiales) ne garde aucune trace métier : elle part avec lui.
/// </summary>
public class UsagesCommercialCommercial(CommercialDbContext db) : IUsagesCommercial
{
    public async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default)
    {
        var usages = new List<UsageReferentiel>();
        void Ajouter(string libelle, int n) { if (n > 0) usages.Add(new UsageReferentiel(libelle, n)); }
        Ajouter("affaire(s)", await db.Affaires.CountAsync(a => a.CommercialId == commercialId, ct));
        // Un client dont il est titulaire, aujourd'hui ou dans l'historique du portefeuille (le CA passé lui reste attribué).
        var clients = await db.Conditions.Where(c => c.CommercialId == commercialId).Select(c => c.FicheId)
            .Union(db.Portefeuille.Where(h => h.CommercialId == commercialId).Select(h => h.FicheId)).Distinct().CountAsync(ct);
        Ajouter("client(s)", clients);
        Ajouter("demande(s) de devis", await db.DemandesDevis.CountAsync(d => d.CommercialId == commercialId, ct));
        Ajouter("objectif(s) annuel(s)", await db.Objectifs.CountAsync(o => o.CommercialId == commercialId, ct));
        return usages;
    }

    public async Task RetirerAsync(Guid commercialId, CancellationToken ct = default) =>
        await db.Equipe.Where(m => m.UserId == commercialId).ExecuteDeleteAsync(ct);
}
