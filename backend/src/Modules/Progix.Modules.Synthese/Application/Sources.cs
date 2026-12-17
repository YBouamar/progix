using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Application;

/// <summary>
/// Données des autres modules, lues seulement par leurs contrats (jamais dans leurs tables) et gardées le temps d'une requête :
/// un état qui en réunit plusieurs (fiche d'un client) ne relit pas deux fois la même source.
/// </summary>
public class Sources(ISyntheseProjets syntheseProjets, ISituationsProjets situations, IPartenairesLookup partenaires, IProjetsLookup projetsLookup, IDevisLookup devis,
    ICarnetProjets carnetProjets, IEnumerable<ICarnetVentes> carnetsVentes, IEnumerable<ICreancesClients> creances, IEnumerable<IChiffreAffairesClients> chiffres,
    IEnumerable<IPiecesAffaire> piecesAffaire, IEnumerable<ISyntheseNegoce> negoce, IEnumerable<ISyntheseCommercial> commercial)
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
        Garder($"projets|{entite}", () => syntheseProjets.ProjetsAsync(entite, ct));

    /// <summary>Projets des deux sociétés par identifiant : un règlement ou une facture désigne un projet, quelle que soit la société filtrée.</summary>
    public async Task<IReadOnlyDictionary<Guid, ProjetSynthese>> ProjetsParIdAsync(CancellationToken ct) =>
        await Garder("projets-id", async () => (IReadOnlyDictionary<Guid, ProjetSynthese>)(await ProjetsAsync(null, ct)).ToDictionary(p => p.Id));

    public async Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var liste = ids.Distinct().ToList();
        return liste.Count == 0 ? new Dictionary<Guid, string>() : await partenaires.NomsAsync(liste, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        (await situations.SituationsAsync(ids, ct)).ToDictionary(s => s.ProjetId);

    public Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct) => situations.DepensesAsync(du, au, entite, ct);

    public async Task<IReadOnlyDictionary<Guid, CommandeProjet>> CommandesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? new Dictionary<Guid, CommandeProjet>() : await devis.ValidesParProjetsAsync(ids, ct);

    public async Task<IReadOnlyDictionary<Guid, LivraisonsProjet>> LivraisonsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        (await carnetProjets.LivraisonsAsync(ids, ct)).ToDictionary(l => l.ProjetId);

    public async Task<IReadOnlyList<CommandeVenteResume>> CommandesVenteAsync(string? entite, CancellationToken ct)
    {
        var r = new List<CommandeVenteResume>();
        foreach (var c in carnetsVentes) r.AddRange(await c.CommandesAsync(null, null, entite, ct));
        return r;
    }

    public Task<IReadOnlyList<PieceOuverte>> PiecesOuvertesAsync(string? entite, CancellationToken ct) =>
        Garder($"ouvertes|{entite}", async () =>
        {
            var r = new List<PieceOuverte>();
            foreach (var c in creances) r.AddRange(await c.PiecesOuvertesAsync(entite, ct));
            return (IReadOnlyList<PieceOuverte>)r;
        });

    public Task<IReadOnlyList<RetourImpaye>> RetoursAsync(string? entite, CancellationToken ct) =>
        Garder($"retours|{entite}", async () =>
        {
            var r = new List<RetourImpaye>();
            foreach (var c in creances) r.AddRange(await c.RetoursImpayesAsync(entite, ct));
            return (IReadOnlyList<RetourImpaye>)r;
        });

    public Task<IReadOnlyList<ReglementClient>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct) =>
        Garder($"reglements|{du}|{au}|{entite}", async () =>
        {
            var r = new List<ReglementClient>();
            foreach (var c in creances) r.AddRange(await c.ReglementsAsync(du, au, entite, ct));
            return (IReadOnlyList<ReglementClient>)r.OrderBy(x => x.Date).ToList();
        });

    public async Task<IReadOnlyList<LigneChiffreAffaires>> ChiffreAffairesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct)
    {
        var r = new List<LigneChiffreAffaires>();
        foreach (var c in chiffres) r.AddRange(await c.LignesAsync(du, au, entite, ct));
        return r.OrderBy(x => x.Date).ThenBy(x => x.Numero).ToList();
    }

    /// <summary>Devis des projets donnés (toutes versions), source « projets » du contrat des pièces d'affaire.</summary>
    public async Task<IReadOnlyList<PieceAffaire>> DevisProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct)
    {
        if (projetIds.Count == 0) return [];
        var r = new List<PieceAffaire>();
        foreach (var p in piecesAffaire.Where(p => p.Source == SourcesPieces.Projets)) r.AddRange(await p.PiecesAsync(projetIds, ct));
        return r.Where(p => p.Type == TypesPiece.Devis).ToList();
    }

    public async Task<IReadOnlyList<StockSynthese>> StockAsync(string? entite, CancellationToken ct)
    {
        var r = new List<StockSynthese>();
        foreach (var n in negoce) r.AddRange(await n.StockAsync(entite, ct));
        return r;
    }

    public async Task<IReadOnlyList<AchatSynthese>> AchatsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct)
    {
        var r = new List<AchatSynthese>();
        foreach (var n in negoce) r.AddRange(await n.AchatsAsync(du, au, entite, ct));
        return r;
    }

    public async Task<IReadOnlyList<DemandeDevisSynthese>> DemandesDevisAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct)
    {
        var r = new List<DemandeDevisSynthese>();
        foreach (var c in commercial) r.AddRange(await c.DemandesDevisAsync(du, au, entite, ct));
        return r;
    }

    public async Task<IReadOnlyList<ReclamationSynthese>> ReclamationsAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct)
    {
        var r = new List<ReclamationSynthese>();
        foreach (var c in commercial) r.AddRange(await c.ReclamationsAsync(du, au, entite, ct));
        return r;
    }

    public async Task<IReadOnlyDictionary<Guid, SuiviImpayeSynthese>> SuivisImpayesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var r = new Dictionary<Guid, SuiviImpayeSynthese>();
        foreach (var c in commercial)
            foreach (var (k, v) in await c.SuivisImpayesAsync(ids, ct)) r[k] = v;
        return r;
    }

    public Task<PageClients> ClientsAsync(CancellationToken ct) => partenaires.ClientsAsync(null, 1, 10000, ct);

    public Task<IReadOnlyList<ActiviteResume>> ActivitesAsync(CancellationToken ct) => projetsLookup.ActivitesAsync(ct);

    public Task<PartenaireLegal?> ClientAsync(Guid id, CancellationToken ct) => partenaires.LegalAsync(id, ct);
}
