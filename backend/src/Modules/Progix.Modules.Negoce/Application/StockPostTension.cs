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
            return $"Stock {Entites.Labels[entite]} insuffisant pour la commande usine {reference}. {string.Join(" ; ", manques)}.";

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

    /// <summary>Unité d'un besoin, retrouvée par son symbole ou son libellé ; à défaut, créée, ou la pièce si rien n'est précisé.</summary>
    private async Task<Unite> UniteAsync(string? libelle, CancellationToken ct)
    {
        var t = (libelle ?? "").Trim();
        if (t.Length == 0) return await db.Unites.FirstAsync(u => u.Symbole == "u", ct);
        var bas = t.ToLowerInvariant();
        var u = await db.Unites.FirstOrDefaultAsync(x => x.Symbole.ToLower() == bas || x.Libelle.ToLower() == bas, ct)
            ?? db.Unites.Local.FirstOrDefault(x => x.Symbole.ToLower() == bas || x.Libelle.ToLower() == bas);
        if (u is not null) return u;
        u = new Unite { Libelle = t, Symbole = t.Length <= 10 ? t : t[..10] };
        db.Unites.Add(u);
        return u;
    }
}
