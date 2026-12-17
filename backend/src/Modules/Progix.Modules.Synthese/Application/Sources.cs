using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Application;

/// <summary>
/// Données des autres modules, lues seulement par leurs contrats (jamais dans leurs tables) et gardées le temps d'une requête :
/// un état qui en réunit plusieurs (fiche d'un client) ne relit pas deux fois la même source.
/// </summary>
public class Sources(ISyntheseProjets projets, ISyntheseFacturation facturation, ISyntheseDevis devis, IPartenairesLookup partenaires)
{
    private readonly Dictionary<string, object> _cache = [];

    private async Task<T> Garder<T>(string cle, Func<Task<T>> lire) where T : class
    {
        if (_cache.TryGetValue(cle, out var v)) return (T)v;
        var r = await lire();
        _cache[cle] = r;
        return r;
    }

    public Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct) =>
        Garder($"projets|{entite}", () => projets.ProjetsAsync(entite, ct));

    /// <summary>Projets des deux sociétés par identifiant : un règlement ou une facture désigne un projet, quelle que soit la société filtrée.</summary>
    public async Task<IReadOnlyDictionary<Guid, ProjetSynthese>> ProjetsParIdAsync(CancellationToken ct) =>
        await Garder("projets-id", async () => (IReadOnlyDictionary<Guid, ProjetSynthese>)(await ProjetsAsync(null, ct)).ToDictionary(p => p.Id));

    public async Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var liste = ids.Where(i => i != Guid.Empty).Distinct().ToList();
        return liste.Count == 0 ? new Dictionary<Guid, string>() : await partenaires.NomsAsync(liste, ct);
    }

    public Task<PartenaireLegal?> ClientAsync(Guid id, CancellationToken ct) => partenaires.LegalAsync(id, ct);

    public async Task<IReadOnlyDictionary<Guid, SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        (await facturation.SituationsAsync(ids, ct)).ToDictionary(s => s.ProjetId);

    public Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct) =>
        Garder($"factures|{entite}", () => facturation.FacturesAsync(entite, ct));

    public Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct) =>
        Garder($"reglements|{du}|{au}|{entite}", () => facturation.ReglementsAsync(du, au, entite, ct));

    public Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct) =>
        Garder($"bons|{entite}", () => facturation.BonsAsync(entite, ct));

    public Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct) =>
        facturation.DepensesAsync(du, au, entite, ct);

    public Task<IReadOnlyList<DevisSynthese>> DevisAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct) => devis.DevisAsync(projetIds, ct);

    public Task<IReadOnlyDictionary<Guid, CommandeProjet>> CommandesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct) => devis.CommandesAsync(projetIds, ct);
}
