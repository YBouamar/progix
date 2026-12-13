using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>
/// Le stock du négoce, seul stock de l'entreprise (décidé le 2026-12-12), consommé par les commandes usine de la post-tension.
/// Les articles se trouvent par leur code de la logistique ; un accessoire ou un système encore inconnu du catalogue y est créé.
/// </summary>
public class StockPostTension(NegoceDbContext db, GestionStock stock) : IStockPostTension
{
    public const string Toron = "toron";

    public async Task<string?> ConsommerAsync(string entite, Guid commandeId, string reference, IReadOnlyList<BesoinStock> besoins, string motif, string par, CancellationToken ct = default)
    {
        if (!GestionStock.EntiteValide(entite)) return "Entité inconnue.";
        if (besoins.Any(b => b.Quantite < 0)) return "Un besoin de stock ne peut pas être négatif.";

        // Quantité voulue par article, dans l'unité du stock : le toron se compte en tonnes, la commande en mètres de toron.
        var voulu = new Dictionary<Guid, decimal>();
        var articles = new Dictionary<Guid, Article>();
        foreach (var groupe in besoins.Where(b => b.Quantite > 0).GroupBy(b => b.Code))
        {
            var article = await ArticleAsync(groupe.First(), ct);
            if (article is null) return $"Article de stock introuvable pour « {groupe.Key} ».";
            articles[article.Id] = article;
            var quantite = groupe.Sum(b => b.Quantite);
            voulu[article.Id] = voulu.GetValueOrDefault(article.Id)
                + (article.KgParMetre is { } kg && article.CodeLogistique == Toron ? Valorisation.TonnesDepuisMetres(quantite, kg) : Math.Round(quantite, 4));
        }

        var mouvements = await db.Mouvements.Where(m => m.PieceType == ConsommationCommande.Piece && m.PieceId == commandeId).ToListAsync(ct);
        var ecarts = ConsommationCommande.Ecarts(mouvements.Select(m => (m.Entite, m.ArticleId, -m.Quantite)), entite, voulu);
        if (ecarts.Count == 0) return null;
        foreach (var id in ecarts.Select(e => e.ArticleId).Where(id => !articles.ContainsKey(id)).Distinct().ToList())
            articles[id] = await db.Articles.Include(a => a.Unite).FirstAsync(a => a.Id == id, ct);

        // Envoi bloqué si le stock ne suffit pas (décidé le 2026-12-12) : toutes les sorties sont vérifiées avant d'en enregistrer une seule.
        var manques = new List<string>();
        foreach (var e in ecarts.Where(e => e.Quantite > 0))
        {
            var disponible = await stock.StockAsync(e.ArticleId, e.Entite, ct);
            if (disponible < e.Quantite)
            {
                var a = articles[e.ArticleId];
                manques.Add($"{a.Designation} : il manque {Format(e.Quantite - disponible)} {a.Unite?.Symbole} ({Format(Math.Max(disponible, 0))} en stock)");
            }
        }
        if (manques.Count > 0)
        {
            // Rien ne sort ; un article encore inconnu (accessoire) est tout de même créé, pour pouvoir l'approvisionner.
            if (db.ChangeTracker.Entries<Article>().Any(x => x.State == EntityState.Added)) await db.SaveChangesAsync(ct);
            return $"Stock {Entites.Labels[entite]} insuffisant pour la commande usine {reference}. {string.Join(" ; ", manques)}.";
        }

        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var e in ecarts)
        {
            var a = articles[e.ArticleId];
            if (e.Quantite > 0)
            {
                var (m, refus) = await stock.EnregistrerAsync(a, e.Entite, TypesMouvement.Sortie, e.Quantite, null, date, motif, par, ConsommationCommande.Piece, commandeId, reference, ct);
                if (m is null) return $"{a.Designation} : {refus}";
            }
            else
            {
                // Retour au stock au coût auquel la commande avait consommé l'article.
                var sorties = mouvements.Where(m => m.ArticleId == e.ArticleId && m.Entite == e.Entite && m.Quantite < 0).ToList();
                var quantiteSortie = -sorties.Sum(m => m.Quantite);
                decimal? cout = quantiteSortie > 0 ? Math.Round(-sorties.Sum(m => m.Quantite * m.CoutUnitaire) / quantiteSortie, 4) : null;
                var (m, refus) = await stock.EnregistrerAsync(a, e.Entite, TypesMouvement.Correction, -e.Quantite, cout, date, motif, par, ConsommationCommande.Piece, commandeId, reference, ct);
                if (m is null) return $"{a.Designation} : {refus}";
            }
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return "Le stock a été modifié par une autre saisie en même temps. Recommencez.";
        }
        return null;
    }

    public async Task<EtatStockPostTension> EtatAsync(string entite, DateOnly? du, DateOnly? au, CancellationToken ct = default)
    {
        var articles = await db.Articles.AsNoTracking().Include(a => a.Unite).Where(a => a.CodeLogistique != null && a.Actif).ToListAsync(ct);
        static int Rang(string code) => code.StartsWith("ancrage:") ? 0 : code.StartsWith("gaine:") ? 1 : code == Toron ? 2 : 3;
        static int Systeme(string code) => code.Split(':') is [_, var t] && int.TryParse(t, out var n) ? n : 0;
        articles = articles.OrderBy(a => Rang(a.CodeLogistique!)).ThenBy(a => Systeme(a.CodeLogistique!)).ThenBy(a => a.Designation).ToList();
        var stocks = await stock.StocksAsync(articles.Select(a => a.Id), entite, ct);
        var lignes = articles.Select(a =>
        {
            var s = stocks[a.Id][0];
            decimal? metres = a.CodeLogistique == Toron && a.KgParMetre is > 0 ? Math.Round(s.Quantite * 1000m / a.KgParMetre.Value, 1) : null;
            return new LigneStockPostTension(a.CodeLogistique!, a.Designation, a.Unite?.Symbole ?? "", s.Quantite, metres, s.SeuilAlerte, s.SousSeuil);
        }).ToList();
        var ids = articles.Select(a => a.Id).ToList();
        var q = db.Mouvements.AsNoTracking().Where(m => m.Entite == entite && ids.Contains(m.ArticleId));
        if (du is { } d) q = q.Where(m => m.Date >= d);
        if (au is { } f) q = q.Where(m => m.Date <= f);
        var mouvements = await q.OrderByDescending(m => m.Date).ThenByDescending(m => m.CreatedAt).Take(du is null && au is null ? 30 : 300).ToListAsync(ct);
        var parId = articles.ToDictionary(a => a.Id);
        return new EtatStockPostTension(entite, lignes, mouvements.Select(m => new MouvementStockPostTension(
            m.Date, m.CreatedAt, parId[m.ArticleId].Designation, m.Type, m.Quantite, parId[m.ArticleId].Unite?.Symbole ?? "",
            m.PieceType == ConsommationCommande.Piece ? $"Commande usine {m.PieceNumero}" : m.PieceNumero, m.Motif, m.Par)).ToList());
    }

    public async Task DeclarerAsync(IReadOnlyList<BesoinStock> articles, CancellationToken ct = default)
    {
        foreach (var a in articles.Where(a => a.Code != Toron).DistinctBy(a => a.Code)) await ArticleAsync(a, ct);
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
    }

    public async Task AccorderAccessoiresAsync(IReadOnlyCollection<string> desactives, IReadOnlyCollection<string> reactives, CancellationToken ct = default)
    {
        var codes = desactives.Concat(reactives).Distinct().ToList();
        if (codes.Count == 0) return;
        foreach (var a in await db.Articles.Where(a => a.CodeLogistique != null && codes.Contains(a.CodeLogistique)).ToListAsync(ct))
            a.Actif = !desactives.Contains(a.CodeLogistique!);
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
    }

    public const string PieceReprise = "reprise_logistique";

    public Task<bool> RepriseFaiteAsync(CancellationToken ct = default) => db.Mouvements.AnyAsync(m => m.PieceType == PieceReprise, ct);

    public async Task<string?> ReprendreAsync(IReadOnlyList<LigneReprise> lignes, IReadOnlyList<CommandeReprise> commandes, IReadOnlyDictionary<string, decimal> couts,
        string par, CancellationToken ct = default)
    {
        if (await RepriseFaiteAsync(ct)) return "L'ancien stock de la logistique a déjà été repris.";
        if (couts.Values.Any(c => c < 0)) return "Un coût unitaire ne peut pas être négatif.";
        if (lignes.All(l => l.Restant <= 0) && commandes.Count == 0) return "Il n'y a rien à reprendre.";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Tous les articles existent avant les mouvements (accessoires, systèmes rares).
        await DeclarerAsync([.. lignes.Select(l => l.Article), .. commandes.SelectMany(c => c.Besoins)], ct);
        var articles = await db.Articles.Include(a => a.Unite).Where(a => a.CodeLogistique != null).ToDictionaryAsync(a => a.CodeLogistique!, ct);
        decimal Convertir(Article a, decimal q) => a.CodeLogistique == Toron && a.KgParMetre is { } kg ? Valorisation.TonnesDepuisMetres(q, kg) : Math.Round(q, 4);

        // Entrée de départ par entité et article : restant positif + consommation des commandes envoyées, convertie commande par commande
        // comme le fera la consommation, pour que les arrondis du toron tombent juste.
        var entrees = new Dictionary<(string Entite, string Code), decimal>();
        foreach (var l in lignes.Where(l => articles.ContainsKey(l.Article.Code)))
            entrees[(l.Entite, l.Article.Code)] = entrees.GetValueOrDefault((l.Entite, l.Article.Code)) + Convertir(articles[l.Article.Code], Math.Max(l.Restant, 0));
        foreach (var c in commandes)
            foreach (var g in c.Besoins.Where(b => b.Quantite > 0 && articles.ContainsKey(b.Code)).GroupBy(b => b.Code))
                entrees[(c.Entite, g.Key)] = entrees.GetValueOrDefault((c.Entite, g.Key)) + Convertir(articles[g.Key], g.Sum(b => b.Quantite));

        // Coût obligatoire (décidé le 2026-12-12) pour chaque article qui entre en stock : sans lui, la valeur du stock serait fausse.
        var sansCout = entrees.Where(e => e.Value > 0 && !couts.ContainsKey(e.Key.Code)).Select(e => articles[e.Key.Code].Designation).Distinct().ToList();
        if (sansCout.Count > 0) return $"Saisissez le coût unitaire de : {string.Join(", ", sansCout)}.";

        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var ((entite, code), quantite) in entrees.Where(e => e.Value > 0).OrderBy(e => e.Key.Entite))
        {
            var (m, refus) = await stock.EnregistrerAsync(articles[code], entite, TypesMouvement.Entree, quantite, couts[code], date,
                "Reprise du stock de la logistique", par, PieceReprise, null, "Reprise de l'ancien stock", ct);
            if (m is null) return $"{articles[code].Designation} : {refus}";
        }
        // Seuils d'alerte repris, convertis dans l'unité du stock.
        foreach (var l in lignes.Where(l => l.Seuil > 0 && articles.ContainsKey(l.Article.Code)))
            (await stock.SituationAsync(articles[l.Article.Code].Id, l.Entite, ct)).SeuilAlerte = Convertir(articles[l.Article.Code], l.Seuil);
        await db.SaveChangesAsync(ct);

        foreach (var c in commandes)
            if (await ConsommerAsync(c.Entite, c.CommandeId, c.Reference, c.Besoins, "Reprise : commande envoyée avant le stock unique", par, ct) is { } refus)
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return $"Reprise annulée : {refus}";
            }
        await tx.CommitAsync(ct);
        return null;
    }

    private static string Format(decimal q) => q.ToString("0.####", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>Article du code de la logistique ; un accessoire ou une gaine, un ancrage d'un système inconnu sont créés dans la catégorie Post-tension.</summary>
    private async Task<Article?> ArticleAsync(BesoinStock besoin, CancellationToken ct)
    {
        var article = await db.Articles.Include(a => a.Unite).FirstOrDefaultAsync(a => a.CodeLogistique == besoin.Code, ct)
            ?? db.Articles.Local.FirstOrDefault(a => a.CodeLogistique == besoin.Code);
        if (article is not null || besoin.Code == Toron || string.IsNullOrWhiteSpace(besoin.Libelle)) return article;
        var categorie = await db.Categories.FirstOrDefaultAsync(c => c.Libelle == "Post-tension", ct);
        if (categorie is null) return null;
        var unite = await UniteAsync(besoin.Unite, ct);
        var p = besoin.Code.Split(':');
        var code = p[0] switch
        {
            "gaine" => $"GAI-S{p[1]}",
            "ancrage" => $"ANC-S{p[1]}",
            _ => $"ACC-{p[^1][..Math.Min(8, p[^1].Length)].ToUpperInvariant()}",
        };
        article = new Article
        {
            Code = code, Designation = besoin.Libelle.Trim(), CategorieId = categorie.Id, UniteId = unite.Id, Unite = unite,
            Origine = OriginesArticle.Achete, CodeLogistique = besoin.Code,
        };
        db.Articles.Add(article);
        return article;
    }

    /// <summary>Façons d'écrire une unité dans le paramétrage des accessoires, ramenées au symbole du catalogue.</summary>
    private static readonly Dictionary<string, string> Synonymes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["unité"] = "u", ["unite"] = "u", ["unités"] = "u", ["pièce"] = "u", ["piece"] = "u", ["pce"] = "u", ["pc"] = "u",
        ["kilo"] = "kg", ["kilogramme"] = "kg", ["litre"] = "L", ["l"] = "L", ["mètre"] = "m", ["metre"] = "m", ["ml"] = "m",
    };

    /// <summary>Unité d'un besoin, retrouvée par son symbole ou son libellé (ou une écriture courante) ; à défaut, créée, ou la pièce si rien n'est précisé.</summary>
    private async Task<Unite> UniteAsync(string? libelle, CancellationToken ct)
    {
        var t = (libelle ?? "").Trim();
        if (t.Length == 0) return await db.Unites.FirstAsync(u => u.Symbole == "u", ct);
        if (Synonymes.TryGetValue(t, out var symbole)) t = symbole;
        if (t == "L" && !await db.Unites.AnyAsync(u => u.Symbole == "L", ct) && !db.Unites.Local.Any(u => u.Symbole == "L"))
        {
            var litre = new Unite { Libelle = "Litre", Symbole = "L" };
            db.Unites.Add(litre);
            return litre;
        }
        var bas = t.ToLowerInvariant();
        var u = await db.Unites.FirstOrDefaultAsync(x => x.Symbole.ToLower() == bas || x.Libelle.ToLower() == bas, ct)
            ?? db.Unites.Local.FirstOrDefault(x => x.Symbole.ToLower() == bas || x.Libelle.ToLower() == bas);
        if (u is not null) return u;
        u = new Unite { Libelle = t, Symbole = t.Length <= 10 ? t : t[..10] };
        db.Unites.Add(u);
        return u;
    }
}
