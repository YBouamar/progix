using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Application;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Negoce.Application.Reponses;

namespace Progix.Modules.Negoce.Endpoints;

/// <param name="Quantite">Quantité en unité de stock (la quantité comptée pour un inventaire, signée pour une correction).</param>
/// <param name="Metres">Pour un article stocké en tonnes et mesuré en mètres (toron) : le métrage, converti selon le poids au mètre de l'article.</param>
/// <param name="Entite">Entité dont le stock bouge.</param>
public record MouvementInput(Guid ArticleId, string? Entite, string? Type, decimal? Quantite, decimal? Metres, decimal? CoutUnitaire, DateOnly? Date, string? Motif);

public static class StockEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/negoce").WithTags("Négoce - stock").RequireAuthorization().AddEndpointFilter<ConcurrenceFilter>();

        // État du stock d'une entité, ou de toutes : chaque article garde alors le détail par entité, et n'a de coût moyen que par entité.
        g.MapGet("/stock", async (string? entite, string? recherche, Guid? categorieId, bool? sousSeuil, NegoceDbContext db, GestionStock stock, DroitsNegoce droits, ClaimsPrincipal user) =>
        {
            if (entite is not null && !GestionStock.EntiteValide(entite)) return Invalide("entite", "Entité inconnue.");
            var q = db.Articles.AsNoTracking().Include(a => a.Categorie).Include(a => a.Unite).Where(a => a.Actif);
            if (!string.IsNullOrWhiteSpace(recherche)) { var t = recherche.Trim().ToLower(); q = q.Where(a => a.Code.ToLower().Contains(t) || a.Designation.ToLower().Contains(t)); }
            if (categorieId is { } c) q = q.Where(a => a.CategorieId == c);
            var articles = await q.OrderBy(a => a.Categorie!.Ordre).ThenBy(a => a.Designation).ToListAsync();
            var stocks = await stock.StocksAsync(articles.Select(a => a.Id), entite);
            var voitCouts = await droits.VoitPrixAchatAsync(user);
            var lignes = articles.Select(a =>
            {
                var parEntite = stocks[a.Id];
                var une = entite is null ? null : parEntite[0];
                return new
                {
                    id = a.Id, code = a.Code, designation = a.Designation, categorie = a.Categorie?.Libelle, unite = a.Unite?.Symbole, origine = a.Origine,
                    stock = parEntite.Sum(s => s.Quantite), seuilAlerte = une?.SeuilAlerte, sousSeuil = parEntite.Any(s => s.SousSeuil), kgParMetre = a.KgParMetre,
                    coutMoyen = voitCouts ? une?.CoutMoyen : null, valeur = voitCouts ? parEntite.Sum(s => s.Valeur) : (decimal?)null,
                    entites = parEntite.Select(s => new
                    {
                        entite = s.Entite, stock = s.Quantite, seuilAlerte = s.SeuilAlerte, sousSeuil = s.SousSeuil,
                        coutMoyen = voitCouts ? s.CoutMoyen : (decimal?)null, valeur = voitCouts ? s.Valeur : (decimal?)null,
                    }),
                };
            }).Where(l => sousSeuil != true || l.sousSeuil).ToList();
            return Results.Ok(new
            {
                articles = lignes, sousSeuil = lignes.Count(l => l.sousSeuil),
                valeurTotale = voitCouts ? lignes.Sum(l => l.valeur ?? 0) : (decimal?)null,
            });
        });

        g.MapGet("/mouvements", async (Guid? articleId, string? entite, string? type, DateOnly? du, DateOnly? au, int? limite, NegoceDbContext db, DroitsNegoce droits, ClaimsPrincipal user) =>
        {
            var q = db.Mouvements.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(entite)) q = q.Where(m => m.Entite == entite);
            if (articleId is { } a) q = q.Where(m => m.ArticleId == a);
            if (!string.IsNullOrWhiteSpace(type)) q = q.Where(m => m.Type == type);
            if (du is { } d) q = q.Where(m => m.Date >= d);
            if (au is { } f) q = q.Where(m => m.Date <= f);
            var voitCouts = await droits.VoitPrixAchatAsync(user);
            var liste = await (from m in q join art in db.Articles.AsNoTracking() on m.ArticleId equals art.Id
                               orderby m.Date descending, m.CreatedAt descending
                               select new { m, art.Code, art.Designation }).Take(Math.Clamp(limite ?? 200, 1, 1000)).ToListAsync();
            return Results.Ok(liste.Select(x => new
            {
                id = x.m.Id, articleId = x.m.ArticleId, entite = x.m.Entite, code = x.Code, designation = x.Designation, type = x.m.Type, quantite = x.m.Quantite,
                coutUnitaire = voitCouts ? x.m.CoutUnitaire : (decimal?)null, date = x.m.Date, motif = x.m.Motif, pieceType = x.m.PieceType, pieceId = x.m.PieceId,
                piece = x.m.PieceType == ConsommationCommande.Piece ? $"Commande usine {x.m.PieceNumero}" : x.m.PieceNumero, par = x.m.Par,
            }));
        });

        g.MapPost("/mouvements", async (MouvementInput input, NegoceDbContext db, GestionStock gestion, DroitsNegoce droits, ClaimsPrincipal user) =>
        {
            if (input.Type is null || !TypesMouvement.Tous.Contains(input.Type)) return Invalide("type", "Type de mouvement inconnu.");
            if (!GestionStock.EntiteValide(input.Entite)) return Invalide("entite", "Choisissez l'entité dont le stock bouge.");
            // Personne d'une seule société : elle ne fait bouger que le stock de la sienne.
            if (user.RefusPiece(input.Entite) is { } interdit) return interdit;
            var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == input.ArticleId);
            if (article is null) return Invalide("articleId", "Article introuvable.");
            if (!article.Actif) return Conflit("Cet article est désactivé.");
            if (input.Type == TypesMouvement.Production && article.Origine != OriginesArticle.Produit) return Conflit("L'entrée « Production » ne concerne que les articles produits.");
            decimal saisie;
            if (input.Metres is { } metres)
            {
                if (article.KgParMetre is not { } kg) return Conflit("Cet article n'a pas de poids au mètre : saisissez la quantité dans son unité.");
                saisie = Valorisation.TonnesDepuisMetres(metres, kg);
            }
            else if (input.Quantite is { } q) saisie = q;
            else return Invalide("quantite", "La quantité est obligatoire.");
            // Le coût d'une entrée ne se saisit qu'avec le droit sur les prix d'achat ; sinon l'entrée se fait au coût moyen en cours.
            var cout = await droits.ModifiePrixAchatAsync(user) ? input.CoutUnitaire : null;
            var (m, refus) = await gestion.EnregistrerAsync(article, input.Entite!, input.Type, saisie, cout, input.Date ?? DateOnly.FromDateTime(DateTime.Today), input.Motif, user.UserName());
            if (m is null) return Conflit($"Stock {Entites.Labels[input.Entite!]} : {refus}");
            await db.SaveChangesAsync();
            return Results.Ok(new { id = m.Id, quantite = m.Quantite, stock = await gestion.StockAsync(article.Id, input.Entite!) });
        });
    }
}
