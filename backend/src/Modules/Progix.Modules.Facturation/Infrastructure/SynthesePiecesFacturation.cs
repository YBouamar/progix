using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>
/// Pièces de la post-tension et des autres activités pour le Centre d'infos (2026-12-20) : factures et leurs lignes, avoirs, règlements de tous états,
/// bons de livraison et d'intervention valorisés. Le réglé d'une facture est celui de <see cref="Imputation.Imputer"/>, le même que partout ailleurs.
/// Les cessions entre sociétés du groupe sont rendues et signalées : le module Synthèse les écarte des états de créances (D18).
/// </summary>
public class SynthesePiecesFacturation(FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis) : ISynthesePieces
{
    public string Source => SourcesPieces.Projets;

    public async Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default)
    {
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Include(f => f.Lignes)
            .Where(f => string.IsNullOrEmpty(entite) || f.Entite == entite).AsSplitQuery().ToListAsync(ct);
        if (factures.Count == 0) return [];
        // Imputation par projet, toutes factures du projet chargées (ordre d'imputation respecté, quelle que soit la société filtrée).
        await db.ImputerAsync(factures, ct);
        var groupe = await ClientsGroupe.IdsAsync(partenaires, ct);
        return factures.OrderBy(f => f.DateFacture).ThenBy(f => f.Numero).Select(f => new FactureSynthese(Source, f.Id, f.Numero, f.Entite, f.ProjetId, f.ProjetCode,
            f.ClientId, f.ClientNom, f.DateFacture, f.Echeance, f.NetHT, f.TotalTTC, f.Regle, f.EffetsEnAttente,
            f.Avoirs.OrderBy(a => a.DateAvoir).Select(a => new AvoirSynthese(a.Numero, a.DateAvoir, a.MontantHT, a.TotalTTC, a.Total, a.Annule)).ToList(), f.TauxTva,
            f.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneFactureSynthese(l.DalleId, l.Libelle, l.Surface, l.PrixM2, l.MontantHT, l.Unite)).ToList(),
            f.Annulee, groupe.Contains(f.ClientId))).ToList();
    }

    public async Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var liste = await db.Encaissements.AsNoTracking()
            .Where(e => e.DatePaiement >= du && e.DatePaiement <= au && (string.IsNullOrEmpty(entite) || e.Entite == entite))
            .OrderBy(e => e.DatePaiement).ThenBy(e => e.CreatedAt).ToListAsync(ct);
        if (liste.Count == 0) return [];
        var groupe = await ClientsGroupe.IdsAsync(partenaires, ct);
        return liste.Select(e => new ReglementSynthese(Source, e.Id, e.Entite, e.ProjetId, e.ProjetCode, e.ClientId, e.ClientNom, e.DatePaiement, e.Mode, e.Montant,
            e.Reference, e.Banque, e.EcheanceEffet, e.NumeroRecu, e.Remboursement, e.Annule, e.RetourneImpaye, e.RetourneLe, e.MotifAnnulation, e.FactureId,
            e.Dalles.Select(d => d.DalleId).ToList(), groupe.Contains(e.ClientId))).ToList();
    }

    public async Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default)
    {
        var bons = await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes)
            .Where(b => string.IsNullOrEmpty(entite) || b.Entite == entite).OrderBy(b => b.DateLivraison).ThenBy(b => b.Numero).ToListAsync(ct);
        if (bons.Count == 0) return [];
        var ids = bons.Select(b => b.ProjetId).Distinct().ToList();
        // Client du bon : celui du projet ; son exonération de TVA décide du TTC estimé, comme pour la future facture.
        var infos = await projets.ProjetsAsync(ids, ct);
        var fiches = await partenaires.FichesAsync(infos.Values.Select(p => p.ClientId).Distinct(), ct);
        var groupe = await ClientsGroupe.IdsAsync(partenaires, ct);
        var resultat = new List<BonSynthese>();
        foreach (var g in bons.GroupBy(b => b.ProjetId))
        {
            var valides = await devis.ValidesAsync(g.Key, ct);
            var client = infos.GetValueOrDefault(g.Key)?.ClientId ?? Guid.Empty;
            var exonere = fiches.GetValueOrDefault(client)?.ExonereTva ?? false;
            foreach (var b in g)
            {
                var lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => ValorisationSynthese.Ligne(l, valides)).ToList();
                var ht = lignes.Sum(l => l.MontantHT);
                resultat.Add(new BonSynthese(Source, b.Id, b.Numero, b.Entite, b.ProjetId, client, b.DateLivraison, b.FactureId, b.FactureId is null, ht,
                    ValorisationBons.Ttc(ht, exonere), lignes, b.Intervention, groupe.Contains(client)));
            }
        }
        return resultat.OrderBy(b => b.Date).ThenBy(b => b.Numero).ToList();
    }
}

/// <summary>Valorisation d'une ligne de bon pour le Centre d'infos (sans base de données, testable).</summary>
internal static class ValorisationSynthese
{
    /// <summary>
    /// Ligne livrée au prix net du devis validé le plus récent qui contient la dalle ou la zone, sans déduire d'acompte (il ne livre rien) :
    /// quantité du devis pour une ligne hors m², sinon la surface imprimée sur le bon (surface facturée par défaut, 2026-12-17). Prix nul si la dalle
    /// n'est dans aucun devis validé.
    /// </summary>
    public static LigneBonSynthese Ligne(LigneLivraison l, IReadOnlyList<DevisValide> devis)
    {
        var d = devis.FirstOrDefault(x => x.PrixNet.ContainsKey(l.DalleId));
        var q = d?.Quantites?.GetValueOrDefault(l.DalleId);
        var quantite = q?.Quantite ?? SurfaceFacturation.ParDefaut(l);
        var prix = d?.PrixNet[l.DalleId] ?? 0;
        return new LigneBonSynthese(l.DalleId, l.Reference, l.Emplacement, quantite, prix, Math.Round(prix * quantite, 2), q?.Unite);
    }
}
