using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>
/// Chiffre d'affaires facturé de la post-tension et des autres activités, pour le CA commercial HT (activité commerciale, lot 2, décision D1).
/// Net HT (acompte déjà facturé déduit), avoir à sa propre date, cessions entre sociétés du groupe exclues (décision D18).
/// </summary>
public class ChiffreAffairesFacturation(FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires) : IChiffreAffairesClients
{
    public string Source => SourcesPieces.Projets;

    public async Task<IReadOnlyList<LigneChiffreAffaires>> LignesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        if (au < du) return [];
        // Factures de la période, et factures plus anciennes dont un avoir tombe dans la période.
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs)
            .Where(f => (f.DateFacture >= du && f.DateFacture <= au) || f.Avoirs.Any(a => !a.Annule && a.DateAvoir >= du && a.DateAvoir <= au))
            .ToListAsync(ct);
        var exclus = await ClientsGroupe.IdsAsync(partenaires, ct);
        var infos = await projets.ProjetsAsync(factures.Select(f => f.ProjetId).Distinct(), ct);
        var activites = infos.ToDictionary(p => p.Key, p => p.Value.Activite);
        return CalculChiffreAffaires.Lignes(factures, du, au, entite, exclus, activites);
    }
}

/// <summary>Règles du CA commercial lu dans la facturation, sans base de données (testables).</summary>
internal static class CalculChiffreAffaires
{
    public const string ActiviteParDefaut = "post_tension";

    /// <summary>
    /// Une ligne par facture datée de la période (net HT, TTC) et une ligne par avoir non annulé daté de la période (montants négatifs).
    /// Une facture ne s'annule que par un avoir total : elle reste comptée à sa date et l'avoir total la compense à la sienne.
    /// L'ancienne facture d'acompte compte pour son montant, la facture de livraison qui suit pour son net (acompte déduit) : aucun double compte.
    /// </summary>
    public static List<LigneChiffreAffaires> Lignes(IEnumerable<Facture> factures, DateOnly du, DateOnly au, string? entite,
        IReadOnlySet<Guid> clientsExclus, IReadOnlyDictionary<Guid, string> activites)
    {
        var lignes = new List<LigneChiffreAffaires>();
        foreach (var f in factures)
        {
            if (clientsExclus.Contains(f.ClientId)) continue;
            var activite = activites.GetValueOrDefault(f.ProjetId) ?? ActiviteParDefaut;
            if ((string.IsNullOrEmpty(entite) || f.Entite == entite) && f.DateFacture >= du && f.DateFacture <= au)
                lignes.Add(new LigneChiffreAffaires(SourcesPieces.Projets, TypesPiece.Facture, f.Id, f.Numero, f.Entite, f.ClientId, f.ProjetId, null,
                    activite, f.DateFacture, f.NetHT, f.TotalTTC));
            foreach (var a in f.Avoirs.Where(a => !a.Annule && a.DateAvoir >= du && a.DateAvoir <= au && (string.IsNullOrEmpty(entite) || a.Entite == entite)))
                lignes.Add(new LigneChiffreAffaires(SourcesPieces.Projets, TypesPiece.Avoir, a.Id, a.Numero, a.Entite, f.ClientId, f.ProjetId, null,
                    activite, a.DateAvoir, -a.MontantHT, -a.TotalTTC));
        }
        return lignes.OrderBy(l => l.Date).ThenBy(l => l.Numero).ToList();
    }
}

/// <summary>Fiches client des sociétés du groupe (cession de BECOMAR à AFRICA PT), exclues de toutes les lectures commerciales (décision D18).</summary>
internal static class ClientsGroupe
{
    public static async Task<IReadOnlySet<Guid>> IdsAsync(IPartenairesLookup partenaires, CancellationToken ct = default)
    {
        var ids = new HashSet<Guid>();
        foreach (var code in Entites.Labels.Keys)
            if (await partenaires.FicheGroupeAsync(code, ct) is { } fiche) ids.Add(fiche.Id);
        return ids;
    }
}
