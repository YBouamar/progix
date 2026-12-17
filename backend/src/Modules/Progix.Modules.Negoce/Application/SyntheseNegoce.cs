using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>Stock par société et commandes d'achat, pour les états de synthèse (décidés le 2026-12-17).</summary>
public class SyntheseNegoce(NegoceDbContext db, GestionStock stock) : ISyntheseNegoce
{
    public async Task<IReadOnlyList<StockSynthese>> StockAsync(string? entite, CancellationToken ct = default)
    {
        var articles = await db.Articles.AsNoTracking().Include(a => a.Categorie).Include(a => a.Unite).Where(a => a.Actif)
            .OrderBy(a => a.Categorie!.Ordre).ThenBy(a => a.Code).ToListAsync(ct);
        var stocks = await stock.StocksAsync(articles.Select(a => a.Id), string.IsNullOrEmpty(entite) ? null : entite, ct);
        return articles.SelectMany(a => stocks[a.Id].Select(s => new StockSynthese(s.Entite, a.Code, a.Designation, a.Categorie?.Libelle ?? "",
            a.Unite?.Symbole is { Length: > 0 } u ? u : a.Unite?.Libelle ?? "", s.Quantite, s.SeuilAlerte, s.CoutMoyen, s.PrixVente))).ToList();
    }

    public async Task<IReadOnlyList<AchatSynthese>> AchatsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var commandes = await db.CommandesAchat.AsNoTracking().Include(c => c.Lignes).Include(c => c.Paiements)
            .Where(c => c.DateCommande >= du && c.DateCommande <= au && (string.IsNullOrEmpty(entite) || c.Entite == entite))
            .OrderBy(c => c.DateCommande).ThenBy(c => c.Numero).ToListAsync(ct);
        return commandes.Select(c => new AchatSynthese(c.Id, c.Numero, c.Entite, c.FournisseurNom, c.DateCommande, c.Etat, c.TotalTTC, c.Paye, c.Cession)).ToList();
    }
}
