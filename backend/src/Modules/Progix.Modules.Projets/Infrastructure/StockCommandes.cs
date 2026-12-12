using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Les tendons dans le stock (décidé le 2026-12-12) : une commande usine envoyée au chantier consomme son contenu dans le stock unique,
/// tenu par le négoce, dans l'entité de son projet. Toute modification, annulation, remise « À préparer » ou changement d'entité
/// fait corriger l'écart. Une hausse que le stock ne couvre pas est refusée : l'appelant n'enregistre alors pas son changement.
/// </summary>
public static class StockCommandes
{
    /// <summary>
    /// Besoins de stock d'une commande : rien tant qu'elle n'est pas envoyée (ou si elle est annulée) ; sinon ancrages, gaine et mètres de toron
    /// par système, et les accessoires du paramétrage. Un accessoire hors catalogue ne touche pas le stock.
    /// </summary>
    public static IReadOnlyList<BesoinStock> Besoins(CommandeUsine c, IReadOnlyList<Accessoire> parametres)
    {
        if (!c.Consommee) return [];
        var besoins = new List<BesoinStock>();
        foreach (var g in c.Lignes.GroupBy(l => l.Torons).OrderBy(g => g.Key))
        {
            besoins.Add(new BesoinStock($"ancrage:{g.Key}", g.Sum(l => l.Ancrages), $"Ancrage S{g.Key}", "u"));
            besoins.Add(new BesoinStock($"gaine:{g.Key}", g.Sum(l => l.Gaine), $"Gaine S{g.Key}", "m"));
        }
        var toron = c.Lignes.Sum(l => l.MetresTorons);
        if (toron > 0) besoins.Add(new BesoinStock("toron", toron));
        foreach (var a in c.Accessoires.Where(a => a.Quantite > 0))
            if ((a.AccessoireId is { } id ? parametres.FirstOrDefault(x => x.Id == id) : parametres.FirstOrDefault(x => x.Libelle == a.Libelle)) is { } p)
                besoins.Add(new BesoinStock($"accessoire:{p.Id:N}", a.Quantite, p.Libelle, p.Unite));
        return besoins;
    }

    /// <summary>Référence lisible de la commande dans les mouvements de stock : « APT-2026-00012, dalle 03A, n° 2 ».</summary>
    public static string Reference(Projet p, Dalle d, CommandeUsine c) => $"{p.Code}, dalle {d.Suffixe}, n° {c.Numero}";

    /// <summary>
    /// Met le stock en accord avec la commande telle qu'elle est en mémoire (avant son enregistrement), dans l'entité du projet,
    /// ou dans <paramref name="entite"/> si le projet est en train d'en changer. Renvoie le message de refus si le stock ne suffit pas.
    /// </summary>
    public static async Task<string?> SynchroniserAsync(ProjetsDbContext db, IStockPostTension stock, CommandeUsine c, string motif, string par,
        string? entite = null, CancellationToken ct = default)
    {
        var lien = await (from d in db.Dalles.AsNoTracking() join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id where d.Id == c.DalleId select new { d, p }).FirstAsync(ct);
        var parametres = await db.Accessoires.AsNoTracking().ToListAsync(ct);
        return await stock.ConsommerAsync(entite ?? lien.p.Entite, c.Id, Reference(lien.p, lien.d, c), Besoins(c, parametres), motif, par, ct);
    }

    /// <summary>
    /// Changement d'entité d'un projet ou extraction de dalles : le stock des commandes envoyées revient à l'ancienne entité et sort de la nouvelle.
    /// Tout ou rien : si la nouvelle entité manque de stock pour une commande, celles déjà déplacées reviennent à l'ancienne, et le refus est renvoyé.
    /// </summary>
    public static async Task<string?> ChangerEntiteAsync(ProjetsDbContext db, IStockPostTension stock, IEnumerable<Guid> dalles, string ancienne, string nouvelle,
        string par, CancellationToken ct = default)
    {
        if (ancienne == nouvelle) return null;
        var ids = dalles.ToList();
        var commandes = await db.CommandesUsine.AsNoTracking().Where(c => ids.Contains(c.DalleId) && c.LivreeLe != null && c.AnnuleeLe == null).ToListAsync(ct);
        var faites = new List<CommandeUsine>();
        foreach (var c in commandes)
        {
            var refus = await SynchroniserAsync(db, stock, c, $"Projet passé de {ancienne} à {nouvelle}", par, nouvelle, ct);
            if (refus is null) { faites.Add(c); continue; }
            foreach (var f in faites) await SynchroniserAsync(db, stock, f, $"Changement d'entité refusé : retour chez {ancienne}", par, ancienne, ct);
            return refus;
        }
        return null;
    }
}
