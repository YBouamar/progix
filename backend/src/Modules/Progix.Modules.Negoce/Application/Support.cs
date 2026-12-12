using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>Réponses d'erreur communes : message en français prêt à afficher.</summary>
public static class Reponses
{
    public static IResult Conflit(string message) => Results.Conflict(new { message });

    public static IResult Invalide(string champ, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [champ] = [message] });
}

/// <summary>Droits fins du négoce, lus dans les droits de la fonction : le prix d'achat et le coût moyen ne sont visibles que de certaines fonctions.</summary>
public class DroitsNegoce
{
    public Task<int> NiveauAsync(ClaimsPrincipal user, string fonctionnalite, CancellationToken ct = default) => Task.FromResult(user.Niveau(fonctionnalite));

    public Task<bool> VoitPrixAchatAsync(ClaimsPrincipal user, CancellationToken ct = default) => Task.FromResult(user.Peut(Droits.NegocePrixAchat));

    public Task<bool> ModifiePrixAchatAsync(ClaimsPrincipal user, CancellationToken ct = default) => Task.FromResult(user.Peut(Droits.NegocePrixAchat, Droits.Modification));

    public Task<bool> ModifiePrixVenteAsync(ClaimsPrincipal user, CancellationToken ct = default) => Task.FromResult(user.Peut(Droits.NegoceGroupes, Droits.Modification));
}

/// <summary>Numéros des documents : devis, bons, factures et avoirs dans la série de l'entité, commandes dans celle du négoce.</summary>
public class Numeros(INumerotationDevis devis, INumerotationFacturation facturation, NegoceDbContext db)
{
    public Task<string> DevisAsync(string entite, int annee, CancellationToken ct = default) => devis.ProchainAsync(entite, annee, ct);

    public Task<string> FacturationAsync(string type, string entite, int annee, CancellationToken ct = default) => facturation.ProchainAsync(type, entite, annee, ct);

    public async Task<string> CommandeVenteAsync(string entite, int annee, CancellationToken ct = default) =>
        $"CMD-{await db.NumeroSuivantAsync($"cmd:{entite}:{annee}", ct):00000}-{annee}";

    public async Task<string> CommandeAchatAsync(string entite, int annee, CancellationToken ct = default) =>
        $"ACH-{await db.NumeroSuivantAsync($"ach:{entite}:{annee}", ct):00000}-{annee}";
}

/// <summary>Stock d'un article chez une entité : quantité, situation (coût moyen, seuil) ; la situation peut ne pas exister encore.</summary>
public record StockEntite(string Entite, decimal Quantite, decimal CoutMoyen, decimal SeuilAlerte, decimal PrixVente = 0)
{
    public bool SousSeuil => Indicateurs.SousSeuil(Quantite, SeuilAlerte);
    public decimal Valeur => Math.Round(Quantite * CoutMoyen, 2);
}

/// <summary>Stock par entité : somme des mouvements de l'entité, valorisée au coût moyen pondéré de l'entité.</summary>
public class GestionStock(NegoceDbContext db)
{
    /// <summary>Entités qui tiennent un stock, dans l'ordre d'affichage.</summary>
    public static IReadOnlyList<string> Entites => [.. SharedKernel.Entites.Labels.Keys];

    public static bool EntiteValide(string? entite) => entite is not null && SharedKernel.Entites.Labels.ContainsKey(entite);

    /// <summary>Stock d'un article chez une entité, mouvements non encore enregistrés compris : plusieurs lignes d'un même bon se cumulent.</summary>
    public async Task<decimal> StockAsync(Guid articleId, string entite, CancellationToken ct = default)
    {
        var enBase = await db.Mouvements.Where(m => m.ArticleId == articleId && m.Entite == entite).SumAsync(m => (decimal?)m.Quantite, ct) ?? 0;
        var enAttente = db.ChangeTracker.Entries<MouvementStock>()
            .Where(e => e.State == EntityState.Added && e.Entity.ArticleId == articleId && e.Entity.Entite == entite).Sum(e => e.Entity.Quantite);
        return enBase + enAttente;
    }

    /// <summary>Stock de chaque article chez chaque entité (toutes les entités figurent, à zéro si besoin). <paramref name="entite"/> limite à une entité.</summary>
    public async Task<Dictionary<Guid, List<StockEntite>>> StocksAsync(IEnumerable<Guid> articles, string? entite = null, CancellationToken ct = default)
    {
        var ids = articles.ToList();
        IReadOnlyList<string> entites = entite is null ? Entites : [entite];
        var quantites = await db.Mouvements.AsNoTracking().Where(m => ids.Contains(m.ArticleId) && entites.Contains(m.Entite))
            .GroupBy(m => new { m.ArticleId, m.Entite }).Select(g => new { g.Key.ArticleId, g.Key.Entite, Total = g.Sum(m => m.Quantite) }).ToListAsync(ct);
        var situations = await db.Situations.AsNoTracking().Where(s => ids.Contains(s.ArticleId) && entites.Contains(s.Entite)).ToListAsync(ct);
        return ids.ToDictionary(id => id, id => entites.Select(e =>
        {
            var sit = situations.FirstOrDefault(s => s.ArticleId == id && s.Entite == e);
            var q = quantites.FirstOrDefault(x => x.ArticleId == id && x.Entite == e)?.Total ?? 0;
            return new StockEntite(e, q, sit?.CoutMoyen ?? 0, sit?.SeuilAlerte ?? 0, sit?.PrixVente ?? 0);
        }).ToList());
    }

    /// <summary>Prix de vente public de chaque article chez une entité (zéro s'il n'est pas encore fixé).</summary>
    public static async Task<Dictionary<Guid, decimal>> PrixVenteAsync(NegoceDbContext db, IEnumerable<Guid> articles, string entite, CancellationToken ct = default)
    {
        var ids = articles.Distinct().ToList();
        var prix = await db.Situations.AsNoTracking().Where(s => ids.Contains(s.ArticleId) && s.Entite == entite).ToDictionaryAsync(s => s.ArticleId, s => s.PrixVente, ct);
        return ids.ToDictionary(id => id, id => prix.GetValueOrDefault(id));
    }

    /// <summary>Situation suivie d'un article chez une entité, créée si elle n'existe pas encore.</summary>
    public async Task<SituationStock> SituationAsync(Guid articleId, string entite, CancellationToken ct = default)
    {
        var s = db.Situations.Local.FirstOrDefault(x => x.ArticleId == articleId && x.Entite == entite)
            ?? await db.Situations.FirstOrDefaultAsync(x => x.ArticleId == articleId && x.Entite == entite, ct);
        if (s is null)
        {
            s = new SituationStock { ArticleId = articleId, Entite = entite };
            db.Situations.Add(s);
        }
        return s;
    }

    /// <summary>
    /// Ajoute un mouvement au contexte (l'appelant enregistre), dans le stock de <paramref name="entite"/>. Une entrée recalcule le coût moyen
    /// de l'entité ; une sortie est valorisée à ce coût moyen. Renvoie le motif de refus si le mouvement est impossible.
    /// </summary>
    public async Task<(MouvementStock? Mouvement, string? Refus)> EnregistrerAsync(Article article, string entite, string type, decimal saisie, decimal? coutUnitaire, DateOnly date,
        string? motif, string par, string? pieceType = null, Guid? pieceId = null, string? pieceNumero = null, CancellationToken ct = default)
    {
        if (!EntiteValide(entite)) return (null, "Entité inconnue.");
        var stock = await StockAsync(article.Id, entite, ct);
        var situation = await SituationAsync(article.Id, entite, ct);
        situation.VersionStock++;
        var (quantite, refus) = Valorisation.Signer(type, saisie, stock, motif);
        if (quantite is not { } q) return (null, refus);
        var cout = situation.CoutMoyen;
        if (q > 0)
        {
            cout = coutUnitaire ?? situation.CoutMoyen;
            if (cout < 0) return (null, "Le coût unitaire ne peut pas être négatif.");
            situation.CoutMoyen = Valorisation.NouveauCoutMoyen(stock, situation.CoutMoyen, q, cout);
            situation.UpdatedAt = DateTime.UtcNow;
        }
        var m = new MouvementStock
        {
            ArticleId = article.Id, Entite = entite, Type = type, Quantite = q, CoutUnitaire = cout, Date = date, Motif = motif?.Trim(),
            PieceType = pieceType, PieceId = pieceId, PieceNumero = pieceNumero, Par = par,
        };
        db.Mouvements.Add(m);
        return (m, null);
    }
}

/// <summary>
/// Protège le stock des saisies simultanées : si un autre enregistrement a touché le même article entre la lecture et l'écriture,
/// la base refuse (verrou optimiste sur le stock de l'article dans l'entité) et l'utilisateur recommence avec le stock à jour.
/// </summary>
public class ConcurrenceFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (DbUpdateConcurrencyException)
        {
            return Reponses.Conflit("Le stock de cet article a été modifié par une autre saisie en même temps. Rechargez l'écran et recommencez.");
        }
    }
}
