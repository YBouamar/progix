using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>
/// Livré et facturé des projets, pour le carnet de commandes HT de l'activité commerciale (lot 2). Les projets dont le client est une
/// société du groupe (cession) n'y figurent pas (décision D18).
/// </summary>
public class CarnetProjetsFacturation(FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis) : ICarnetProjets
{
    public async Task<IReadOnlyList<LivraisonsProjet>> LivraisonsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var infos = await projets.ProjetsAsync(ids, ct);
        var exclus = await ClientsGroupe.IdsAsync(partenaires, ct);
        var retenus = infos.Values.Where(p => !exclus.Contains(p.ClientId)).ToList();
        if (retenus.Count == 0) return [];
        var cles = retenus.Select(p => p.Id).ToList();
        var bons = await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes).Where(b => cles.Contains(b.ProjetId)).ToListAsync(ct);
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Where(f => cles.Contains(f.ProjetId)).ToListAsync(ct);
        var fiches = await partenaires.FichesAsync(retenus.Select(p => p.ClientId).Distinct(), ct);

        var resultat = new List<LivraisonsProjet>();
        foreach (var p in retenus)
        {
            var bonsProjet = bons.Where(b => b.ProjetId == p.Id).ToList();
            var facturesProjet = factures.Where(f => f.ProjetId == p.Id).ToList();
            // Les prix ne se lisent que pour un projet qui a des bons : un appel au module Devis par projet livré.
            var valides = bonsProjet.Count == 0 ? [] : await devis.ValidesAsync(p.Id, ct);
            var exonere = fiches.GetValueOrDefault(p.ClientId)?.ExonereTva ?? false;
            resultat.Add(ValorisationBons.Livraisons(p.Id, p.Entite, bonsProjet, facturesProjet, valides, exonere));
        }
        return resultat;
    }
}

/// <summary>
/// Valorisation des bons de livraison et d'intervention comme la facture qui les reprendra (sans base de données, testable) :
/// prix net du devis validé le plus récent qui contient la dalle, quantité du devis pour une ligne hors m², sinon surface livrée.
/// </summary>
internal static class ValorisationBons
{
    /// <summary>Pourcentage d'acompte déjà facturé par devis (anciennes factures d'acompte non annulées), plafonné à 100.</summary>
    public static Dictionary<Guid, decimal> Acomptes(IEnumerable<Facture> facturesProjet) =>
        facturesProjet.Where(f => f.Type == TypesFacture.Acompte && f.DevisId is not null && !f.Annulee)
            .GroupBy(f => f.DevisId!.Value).ToDictionary(g => g.Key, g => Math.Min(100, g.Sum(f => f.AcomptePct ?? 0)));

    /// <summary>
    /// Montant HT d'une dalle livrée et part d'acompte à déduire, comme <c>FacturesEndpoints.Chiffrer</c>. Null quand la dalle n'est dans aucun
    /// devis validé (prix inconnu : le bon n'est pas encore facturable).
    /// </summary>
    public static (decimal HT, decimal Acompte)? Ligne(LigneLivraison l, IReadOnlyList<DevisValide> devis, IReadOnlyDictionary<Guid, decimal> acomptes)
    {
        var d = devis.FirstOrDefault(x => x.PrixNet.ContainsKey(l.DalleId));
        if (d is null) return null;
        var quantite = d.Quantites?.GetValueOrDefault(l.DalleId)?.Quantite ?? l.Surface;
        var montant = Math.Round(d.PrixNet[l.DalleId] * quantite, 2);
        return (montant, Math.Round(montant * acomptes.GetValueOrDefault(d.Id) / 100m, 2));
    }

    /// <summary>TTC d'un net HT au taux de la facture : 20 %, ou 0 pour un client exonéré (TVA arrondie sur le total, comme la facture).</summary>
    public static decimal Ttc(decimal netHT, bool exonere) => netHT + (exonere ? 0 : Math.Round(netHT * FacturesEndpoints.TauxTva / 100m, 2));

    /// <summary>Valeur TTC d'un bon non facturé : ce que sa facture portera, acompte déjà facturé déduit (il est déjà dans les créances).</summary>
    public static decimal NonFactureTtc(BonLivraison b, IReadOnlyList<DevisValide> devis, IReadOnlyDictionary<Guid, decimal> acomptes, bool exonere)
    {
        var lignes = b.Lignes.Select(l => Ligne(l, devis, acomptes)).Where(x => x is not null).Select(x => x!.Value).ToList();
        return Ttc(lignes.Sum(x => x.HT) - lignes.Sum(x => x.Acompte), exonere);
    }

    /// <summary>
    /// Carnet d'un projet. Livré HT : tous les bons (un bon émis ne s'annule pas), au prix net du devis, sans déduire l'acompte (il ne livre rien).
    /// Facturé HT : net HT des factures moins avoirs non annulés (une facture annulée par avoir total s'efface ainsi d'elle-même).
    /// Non facturé TTC : bons sans facture, valorisés comme leur future facture.
    /// </summary>
    public static LivraisonsProjet Livraisons(Guid projetId, string entite, IReadOnlyCollection<BonLivraison> bons, IReadOnlyCollection<Facture> factures,
        IReadOnlyList<DevisValide> devis, bool exonere)
    {
        var acomptes = Acomptes(factures);
        var livre = bons.SelectMany(b => b.Lignes).Select(l => Ligne(l, devis, acomptes)?.HT ?? 0).Sum();
        var facture = factures.Sum(f => f.NetHT) - factures.SelectMany(f => f.Avoirs).Where(a => !a.Annule).Sum(a => a.MontantHT);
        var nonFacture = bons.Where(b => b.FactureId is null).Sum(b => NonFactureTtc(b, devis, acomptes, exonere));
        var dalles = bons.SelectMany(b => b.Lignes).Select(l => l.DalleId).Distinct().ToList();
        return new LivraisonsProjet(projetId, entite, livre, facture, nonFacture, dalles);
    }
}
