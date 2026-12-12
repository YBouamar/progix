using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Reprise de l'ancien stock de la logistique dans le stock unique (décidée le 2026-12-12) : inventaire de départ par entité et par article,
/// au coût saisi, et rattachement de la consommation des commandes déjà envoyées. L'ancien stock reste en base, en lecture seule.
/// </summary>
public static class RepriseStock
{
    /// <summary>Article de l'ancien stock d'une entité : restant = stock initial + mouvements manuels − consommé par les commandes envoyées.</summary>
    public record Ligne(string Code, string Article, string Unite, decimal Initial, decimal Mouvements, decimal Consomme, decimal Seuil, bool Supprime)
    {
        public decimal Restant => Initial + Mouvements - Consomme;
    }

    private static string Unite(string code, Accessoire? a) =>
        code.StartsWith("ancrage:") ? "u" : code.StartsWith("gaine:") || code == "toron" ? "m" : a?.Unite ?? "u";

    private static string Libelle(string code, Accessoire? a) => code switch
    {
        "toron" => "Toron T15,7",
        _ when code.StartsWith("ancrage:") => $"Ancrage S{code[8..]}",
        _ when code.StartsWith("gaine:") => $"Gaine S{code[6..]}",
        _ => a?.Libelle ?? "Accessoire supprimé",
    };

    /// <summary>Ancien stock d'une entité, article par article (ceux qui ont un stock initial, un mouvement ou une consommation).</summary>
    public static async Task<List<Ligne>> AncienStockAsync(ProjetsDbContext db, string entite, CancellationToken ct = default)
    {
        var livrees = await (from c in db.CommandesUsine.AsNoTracking()
                             join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                             join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                             where p.Entite == entite && c.AnnuleeLe == null && c.LivreeLe != null
                             select c).ToListAsync(ct);
        var parametres = await db.Accessoires.AsNoTracking().ToListAsync(ct);
        var conso = new Dictionary<string, decimal>();
        foreach (var b in livrees.SelectMany(c => StockCommandes.Besoins(c, parametres)))
            conso[b.Code] = conso.GetValueOrDefault(b.Code) + b.Quantite;
        var articles = await db.ArticlesStock.AsNoTracking().Where(a => a.Entite == entite).ToListAsync(ct);
        var mouvements = await db.MouvementsStock.AsNoTracking().Where(m => m.Entite == entite).GroupBy(m => m.Code)
            .Select(g => new { Code = g.Key, Total = g.Sum(m => m.Quantite) }).ToListAsync(ct);
        var codes = articles.Select(a => a.Code).Concat(mouvements.Select(m => m.Code)).Concat(conso.Keys).Distinct();
        static int Rang(string c) => c.StartsWith("ancrage:") ? 0 : c.StartsWith("gaine:") ? 1 : c == "toron" ? 2 : 3;
        static int Systeme(string c) => c.Split(':') is [_, var t] && int.TryParse(t, out var n) ? n : 0;
        return codes.OrderBy(Rang).ThenBy(Systeme).Select(code =>
        {
            var acc = code.StartsWith("accessoire:") ? parametres.FirstOrDefault(x => code == $"accessoire:{x.Id:N}") : null;
            var a = articles.FirstOrDefault(x => x.Code == code);
            return new Ligne(code, Libelle(code, acc), Unite(code, acc), a?.StockInitial ?? 0, mouvements.FirstOrDefault(m => m.Code == code)?.Total ?? 0,
                conso.GetValueOrDefault(code), a?.Seuil ?? 0, code.StartsWith("accessoire:") && acc is null);
        }).Where(l => l.Initial != 0 || l.Mouvements != 0 || l.Consomme != 0).ToList();
    }

    /// <summary>Commandes envoyées et non annulées, avec ce qu'elles consomment, pour rattacher leur consommation à la reprise.</summary>
    public static async Task<List<CommandeReprise>> CommandesEnvoyeesAsync(ProjetsDbContext db, CancellationToken ct = default)
    {
        var lignes = await (from c in db.CommandesUsine.AsNoTracking()
                            join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                            join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                            where c.AnnuleeLe == null && c.LivreeLe != null
                            select new { c, d, p }).ToListAsync(ct);
        var parametres = await db.Accessoires.AsNoTracking().ToListAsync(ct);
        return lignes.Select(x => new CommandeReprise(x.p.Entite, x.c.Id, StockCommandes.Reference(x.p, x.d, x.c), StockCommandes.Besoins(x.c, parametres))).ToList();
    }

    /// <summary>Lignes de reprise de toutes les entités ; un accessoire supprimé du paramétrage n'est pas repris.</summary>
    public static async Task<List<LigneReprise>> LignesAsync(ProjetsDbContext db, CancellationToken ct = default)
    {
        var resultat = new List<LigneReprise>();
        foreach (var entite in Entites.Labels.Keys)
            foreach (var l in (await AncienStockAsync(db, entite, ct)).Where(l => !l.Supprime))
                resultat.Add(new LigneReprise(entite, new BesoinStock(l.Code, 0, l.Article, l.Unite), l.Restant, l.Seuil));
        return resultat;
    }
}
