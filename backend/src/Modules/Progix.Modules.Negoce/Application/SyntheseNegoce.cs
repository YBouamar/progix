using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>Stock par société, commandes d'achat et mouvements de stock, pour les états de synthèse (2026-12-17) et le Centre d'infos (2026-12-20).</summary>
public class SyntheseNegoce(NegoceDbContext db, GestionStock stock) : ISyntheseNegoce
{
    public async Task<IReadOnlyList<StockSynthese>> StockAsync(string? entite, CancellationToken ct = default)
    {
        var articles = await db.Articles.AsNoTracking().Include(a => a.Categorie).Include(a => a.Unite).Where(a => a.Actif)
            .OrderBy(a => a.Categorie!.Ordre).ThenBy(a => a.Code).ToListAsync(ct);
        var stocks = await stock.StocksAsync(articles.Select(a => a.Id), string.IsNullOrEmpty(entite) ? null : entite, ct);
        return articles.SelectMany(a => stocks[a.Id].Select(s => new StockSynthese(s.Entite, a.Code, a.Designation, a.Categorie?.Libelle ?? "",
            UniteDe(a), s.Quantite, s.SeuilAlerte, s.CoutMoyen, s.PrixVente))).ToList();
    }

    public async Task<IReadOnlyList<AchatSynthese>> AchatsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var commandes = await db.CommandesAchat.AsNoTracking().Include(c => c.Lignes).Include(c => c.Paiements)
            .Where(c => c.DateCommande >= du && c.DateCommande <= au && (string.IsNullOrEmpty(entite) || c.Entite == entite))
            .OrderBy(c => c.DateCommande).ThenBy(c => c.Numero).AsSplitQuery().ToListAsync(ct);
        var familles = await FamillesAsync(commandes.SelectMany(c => c.Lignes).Select(l => l.ArticleId), ct);
        return commandes.Select(c => new AchatSynthese(c.Id, c.Numero, c.Entite, c.FournisseurNom, c.DateCommande, c.Etat, c.TotalTTC, c.Paye, c.Cession,
            c.Lignes.Select(l => new LigneAchatSynthese(l.Code, l.Designation, familles.GetValueOrDefault(l.ArticleId) ?? "", l.Unite, l.Quantite, l.QuantiteRecue,
                l.PrixUnitaire)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<MouvementSynthese>> MouvementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var mouvements = await db.Mouvements.AsNoTracking()
            .Where(m => m.Date >= du && m.Date <= au && (string.IsNullOrEmpty(entite) || m.Entite == entite))
            .OrderBy(m => m.Date).ThenBy(m => m.CreatedAt).ToListAsync(ct);
        var ids = mouvements.Select(m => m.ArticleId).Distinct().ToList();
        var articles = await db.Articles.AsNoTracking().Include(a => a.Categorie).Include(a => a.Unite).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        return mouvements.Select(m =>
        {
            var a = articles.GetValueOrDefault(m.ArticleId);
            return new MouvementSynthese(m.Id, m.Entite, m.Date, m.Type, a?.Code ?? "", a?.Designation ?? "", a?.Categorie?.Libelle ?? "", a is null ? "" : UniteDe(a),
                m.Quantite, m.CoutUnitaire, m.Motif, m.PieceType, m.PieceNumero, m.Par);
        }).ToList();
    }

    internal static string UniteDe(Article a) => a.Unite?.Symbole is { Length: > 0 } u ? u : a.Unite?.Libelle ?? "";

    /// <summary>Famille (catégorie du catalogue) de chaque article.</summary>
    internal async Task<Dictionary<Guid, string>> FamillesAsync(IEnumerable<Guid> articles, CancellationToken ct)
    {
        var ids = articles.Distinct().ToList();
        return ids.Count == 0 ? [] : await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, Famille = a.Categorie != null ? a.Categorie.Libelle : "" }).ToDictionaryAsync(x => x.Id, x => x.Famille, ct);
    }
}

/// <summary>
/// Pièces des ventes directes pour le Centre d'infos (2026-12-20) : factures et leurs lignes, avoirs, paiements de tous états, bons de livraison
/// valorisés au prix de la commande. Un « produit » est un article (code, désignation, famille, unité). Cessions rendues et signalées (D18).
/// </summary>
public class SynthesePiecesNegoce(NegoceDbContext db, IPartenairesLookup partenaires, SyntheseNegoce negoce) : ISynthesePieces
{
    public string Source => SourcesPieces.Negoce;

    public async Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default)
    {
        var factures = await db.Documents.AsNoTracking().Include(d => d.Lignes).Include(d => d.Paiements)
            .Where(d => d.Type == TypesVente.Facture && (entite == null || d.Entite == entite)).AsSplitQuery().ToListAsync(ct);
        if (factures.Count == 0) return [];
        var ids = factures.Select(f => f.Id).ToList();
        var avoirs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Avoir && d.ParentId != null && ids.Contains(d.ParentId.Value)).ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, factures.Select(f => f.ClientId), ct);
        var familles = await negoce.FamillesAsync(factures.SelectMany(f => f.Lignes).Select(l => l.ArticleId), ct);
        return factures.OrderBy(f => f.DateDocument).ThenBy(f => f.Numero).Select(f => new FactureSynthese(Source, f.Id, f.Numero, f.Entite, f.ProjetId, f.ProjetCode,
            f.ClientId, f.ClientNom, f.DateDocument, f.Echeance, f.TotalHT, f.TotalTTC, f.Encaisse, 0,
            avoirs.Where(a => a.ParentId == f.Id).OrderBy(a => a.DateDocument)
                .Select(a => new AvoirSynthese(a.Numero, a.DateDocument, a.TotalHT, a.TotalTTC, false, a.Annule)).ToList(),
            f.TauxTva, f.Lignes.Select(l => new LigneFactureSynthese(null, l.Designation, l.Quantite, l.PrixUnitaire, Montants.LigneHT(l.Quantite, l.PrixUnitaire), l.Unite,
                l.Code, familles.GetValueOrDefault(l.ArticleId))).ToList(),
            f.Annule, groupe.Contains(f.ClientId))).ToList();
    }

    public async Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var liste = await (from p in db.PaiementsClient.AsNoTracking()
                           join d in db.Documents.AsNoTracking() on p.FactureId equals d.Id
                           where p.DatePaiement >= du && p.DatePaiement <= au && (entite == null || p.Entite == entite)
                           select new { p, d.ProjetId, d.ProjetCode, d.ClientNom }).ToListAsync(ct);
        if (liste.Count == 0) return [];
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, liste.Select(x => x.p.ClientId), ct);
        return liste.OrderBy(x => x.p.DatePaiement).ThenBy(x => x.p.CreatedAt).Select(x => new ReglementSynthese(Source, x.p.Id, x.p.Entite, x.ProjetId, x.ProjetCode,
            x.p.ClientId, x.ClientNom, x.p.DatePaiement, x.p.Mode, x.p.Montant, x.p.Reference, null, null, null, false, x.p.Annule, x.p.RetourneImpaye, x.p.RetourneLe,
            x.p.MotifAnnulation, x.p.FactureId, [], groupe.Contains(x.p.ClientId))).ToList();
    }

    public async Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default)
    {
        var bons = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Livraison && d.Etat != EtatsVente.Annule && (entite == null || d.Entite == entite)).ToListAsync(ct);
        if (bons.Count == 0) return [];
        // Bons non entièrement facturés : quantités facturées de chaque ligne de commande imputées aux bons les plus anciens.
        var commandeIds = bons.Where(b => b.ParentId != null).Select(b => b.ParentId!.Value).Distinct().ToList();
        var commandes = await db.Documents.AsNoTracking().Include(d => d.Lignes).Where(d => commandeIds.Contains(d.Id)).ToListAsync(ct);
        var enfants = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.ParentId != null && commandeIds.Contains(d.ParentId.Value) && d.Etat != EtatsVente.Annule
                && (d.Type == TypesVente.Livraison || d.Type == TypesVente.Facture)).ToListAsync(ct);
        var nonFactures = commandes.SelectMany(c => CalculsVentes.BonsNonFactures(c, enfants.Where(e => e.ParentId == c.Id)).Select(x => x.Bon.Id)).ToHashSet();
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, bons.Select(b => b.ClientId), ct);
        var familles = await negoce.FamillesAsync(bons.SelectMany(b => b.Lignes).Select(l => l.ArticleId), ct);
        return bons.OrderBy(b => b.DateDocument).ThenBy(b => b.Numero).Select(b =>
        {
            var lignes = b.Lignes.Select(l => new LigneBonSynthese(null, l.Code, l.Designation, l.Quantite, l.PrixUnitaire, Montants.LigneHT(l.Quantite, l.PrixUnitaire),
                string.IsNullOrWhiteSpace(l.Unite) ? "" : l.Unite, familles.GetValueOrDefault(l.ArticleId))).ToList();
            return new BonSynthese(Source, b.Id, b.Numero, b.Entite, b.ProjetId, b.ClientId, b.DateDocument, null, nonFactures.Contains(b.Id), b.TotalHT, b.TotalTTC,
                lignes, false, groupe.Contains(b.ClientId));
        }).ToList();
    }
}

/// <summary>Devis de vente directe pour la liste des devis du Centre d'infos (2026-12-20).</summary>
public class SyntheseDevisNegoce(NegoceDbContext db) : ISyntheseDevis
{
    public string Source => SourcesPieces.Negoce;

    private static string Libelle(string etat) => etat switch
    {
        EtatsVente.Ouvert => "En cours", EtatsVente.Accepte => "Accepté", EtatsVente.Refuse => "Refusé", EtatsVente.Annule => "Annulé", _ => etat,
    };

    public async Task<IReadOnlyList<DevisSynthese>> DevisAsync(string? entite, CancellationToken ct = default) =>
        (await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Devis && (entite == null || d.Entite == entite)).OrderBy(d => d.Numero).ToListAsync(ct))
            .Select(d => new DevisSynthese(Source, d.Id, d.Numero, 1, null, d.Entite, d.ProjetId, d.ClientId, d.Etat, Libelle(d.Etat), d.Etat == EtatsVente.Accepte, false,
                d.DateDocument, null, null, d.TotalHT, d.TotalTTC, null, 0))
            .ToList();
}
