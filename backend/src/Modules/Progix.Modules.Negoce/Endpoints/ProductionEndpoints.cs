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

public record LigneProductionInput(string? Nom, bool? Actif);
public record DeclarationProductionInput(DateOnly? Date, Guid LigneId, Guid ArticleId, decimal QuantiteBonne, decimal QuantiteRebut, string? Notes);

/// <summary>Production de l'usine (lot 3 BECOMAR) : lignes de production, déclarations, taux de rebut.</summary>
public static class ProductionEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/negoce/production").WithTags("Négoce - production").RequireAuthorization().AddEndpointFilter<ConcurrenceFilter>();

        // Lignes de production : lisibles par tous (formulaire de déclaration), réglées par les détenteurs de la fonctionnalité.
        g.MapGet("/lignes", async (NegoceDbContext db) =>
            Results.Ok(await db.LignesProduction.AsNoTracking().OrderByDescending(l => l.Actif).ThenBy(l => l.Nom)
                .Select(l => new { id = l.Id, nom = l.Nom, actif = l.Actif, declarations = db.DeclarationsProduction.Count(d => d.LigneId == l.Id && !d.Annule) }).ToListAsync()));

        g.MapPost("/lignes", async (LigneProductionInput input, NegoceDbContext db) =>
        {
            var nom = (input.Nom ?? "").Trim();
            if (nom.Length == 0) return Invalide("nom", "Le nom de la ligne est obligatoire.");
            if (await db.LignesProduction.AnyAsync(l => l.Nom == nom)) return Conflit("Une ligne porte déjà ce nom.");
            var l = new LigneProduction { Nom = nom };
            db.LignesProduction.Add(l);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = l.Id });
        });

        g.MapPut("/lignes/{id:guid}", async (Guid id, LigneProductionInput input, NegoceDbContext db) =>
        {
            var l = await db.LignesProduction.FirstOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            var nom = (input.Nom ?? "").Trim();
            if (nom.Length == 0) return Invalide("nom", "Le nom de la ligne est obligatoire.");
            if (await db.LignesProduction.AnyAsync(x => x.Nom == nom && x.Id != id)) return Conflit("Une ligne porte déjà ce nom.");
            l.Nom = nom; l.Actif = input.Actif ?? l.Actif; l.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id });
        });

        // Une ligne déjà déclarée se désactive au lieu d'être supprimée : les déclarations gardent leur ligne.
        g.MapDelete("/lignes/{id:guid}", async (Guid id, NegoceDbContext db) =>
        {
            var l = await db.LignesProduction.FirstOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (await db.DeclarationsProduction.AnyAsync(d => d.LigneId == id)) return Conflit("Cette ligne a des déclarations : désactivez-la plutôt.");
            db.LignesProduction.Remove(l);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/declarations", async (DateOnly? du, DateOnly? au, Guid? articleId, Guid? ligneId, string? recherche, NegoceDbContext db) =>
        {
            var q = db.DeclarationsProduction.AsNoTracking();
            if (du is { } d1) q = q.Where(d => d.DateProduction >= d1);
            if (au is { } d2) q = q.Where(d => d.DateProduction <= d2);
            if (articleId is { } a) q = q.Where(d => d.ArticleId == a);
            if (ligneId is { } l) q = q.Where(d => d.LigneId == l);
            if (!string.IsNullOrWhiteSpace(recherche)) { var t = recherche.Trim().ToLower(); q = q.Where(d => d.Numero.ToLower().Contains(t) || d.NumeroLot.ToLower().Contains(t) || d.Designation.ToLower().Contains(t)); }
            var liste = await q.OrderByDescending(d => d.DateProduction).ThenByDescending(d => d.Numero).Take(500).ToListAsync();
            return Results.Ok(liste.Select(Dto));
        });

        g.MapPost("/declarations", async (DeclarationProductionInput input, NegoceDbContext db, GestionStock stock, ClaimsPrincipal user) =>
        {
            if (Production.Refus(input.QuantiteBonne, input.QuantiteRebut) is { } refus) return Conflit(refus);
            var date = input.Date ?? DateOnly.FromDateTime(DateTime.Today);
            if (date > DateOnly.FromDateTime(DateTime.Today)) return Conflit("La date de production ne peut pas être dans le futur.");
            var ligne = await db.LignesProduction.AsNoTracking().FirstOrDefaultAsync(l => l.Id == input.LigneId);
            if (ligne is null) return Invalide("ligneId", "Ligne de production introuvable.");
            if (!ligne.Actif) return Conflit($"La ligne « {ligne.Nom} » est désactivée.");
            var article = await db.Articles.Include(a => a.Unite).FirstOrDefaultAsync(a => a.Id == input.ArticleId);
            if (article is null) return Invalide("articleId", "Article introuvable.");
            if (!article.Actif) return Conflit($"L'article « {article.Designation} » est désactivé.");
            if (article.Origine != OriginesArticle.Produit) return Conflit($"« {article.Designation} » est un article acheté : il ne se déclare pas en production.");
            var actives = db.DeclarationsProduction.Where(d => !d.Annule && d.ArticleId == article.Id);
            if (await actives.FirstOrDefaultAsync(d => d.DateProduction == date && d.LigneId == ligne.Id) is { } meme)
                return Conflit($"La production de « {article.Designation} » du {date:dd/MM/yyyy} sur {ligne.Nom} est déjà déclarée ({meme.Numero}) : annulez-la pour la corriger.");
            // Numéro de lot automatique : rang de la déclaration de cet article ce jour-là, annulées comprises.
            var rang = await db.DeclarationsProduction.CountAsync(d => d.ArticleId == article.Id && d.DateProduction == date) + 1;
            var lot = Production.NumeroLot(article.Code, date, rang);
            while (await db.DeclarationsProduction.AnyAsync(d => d.ArticleId == article.Id && d.NumeroLot == lot)) lot = Production.NumeroLot(article.Code, date, ++rang);
            var d = new DeclarationProduction
            {
                DateProduction = date, LigneId = ligne.Id, LigneNom = ligne.Nom, ArticleId = article.Id, Code = article.Code, Designation = article.Designation,
                Unite = article.Unite?.Symbole ?? "", QuantiteBonne = input.QuantiteBonne, QuantiteRebut = input.QuantiteRebut, NumeroLot = lot,
                Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(), Par = user.UserName(),
            };
            d.Numero = $"PRD-{await db.NumeroSuivantAsync($"prd:{date.Year}"):00000}-{date.Year}";
            d.CoutUnitaire = (await stock.SituationAsync(article.Id, d.Entite)).CoutMoyen;
            // Seule la quantité bonne entre en stock, au coût moyen de l'article : le rebut reste hors stock.
            if (d.QuantiteBonne > 0)
            {
                var (m, motif) = await stock.EnregistrerAsync(article, d.Entite, TypesMouvement.Production, d.QuantiteBonne, null, date,
                    $"Production {d.Numero}, lot {lot}", user.UserName(), "production", d.Id, d.Numero);
                if (m is null) return Conflit(motif!);
                d.CoutUnitaire = m.CoutUnitaire;
            }
            db.DeclarationsProduction.Add(d);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = d.Id, numero = d.Numero });
        });

        // Correction : la déclaration s'annule avec un motif, ses articles ressortent du stock s'ils y sont encore ; une nouvelle la remplace.
        g.MapPost("/declarations/{id:guid}/annuler", async (Guid id, MotifInput input, NegoceDbContext db, GestionStock stock, ClaimsPrincipal user) =>
        {
            var d = await db.DeclarationsProduction.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Annule) return Conflit("Cette déclaration est déjà annulée.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            if (d.QuantiteBonne > 0)
            {
                var article = await db.Articles.FirstAsync(a => a.Id == d.ArticleId);
                var enStock = await stock.StockAsync(article.Id, d.Entite);
                var (m, _) = await stock.EnregistrerAsync(article, d.Entite, TypesMouvement.Correction, -d.QuantiteBonne, null, DateOnly.FromDateTime(DateTime.Today),
                    $"Annulation de la production {d.Numero}", user.UserName(), "production", d.Id, d.Numero);
                if (m is null)
                    return Conflit($"« {d.Designation} » : {d.QuantiteBonne:0.####} {d.Unite} à reprendre du stock de {Entites.Labels[d.Entite]}, qui n'en a plus que {enStock:0.####}. La déclaration ne peut pas être annulée.");
            }
            d.Annule = true; d.MotifAnnulation = input.Motif.Trim(); d.AnnulePar = user.UserName(); d.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id });
        }).Exige(Droits.ProductionAnnulation);

        g.MapGet("/rebut", async (int? annee, NegoceDbContext db) =>
        {
            var a = annee ?? DateTime.Today.Year;
            var liste = await db.DeclarationsProduction.AsNoTracking().Where(d => !d.Annule && d.DateProduction.Year == a).ToListAsync();
            var taux = Production.TauxParMois(liste);
            var bonne = liste.Sum(d => d.QuantiteBonne);
            var rebut = liste.Sum(d => d.QuantiteRebut);
            return Results.Ok(new { annee = a, lignes = taux, articles = liste.GroupBy(d => d.ArticleId).Count(), tauxAnnuel = Production.Taux(bonne, rebut) });
        });
    }

    private static object Dto(DeclarationProduction d) => new
    {
        id = d.Id, numero = d.Numero, entite = d.Entite, date = d.DateProduction, ligneId = d.LigneId, ligne = d.LigneNom, articleId = d.ArticleId, code = d.Code,
        designation = d.Designation, unite = d.Unite, quantiteBonne = d.QuantiteBonne, quantiteRebut = d.QuantiteRebut, taux = Production.Taux(d.QuantiteBonne, d.QuantiteRebut),
        numeroLot = d.NumeroLot, notes = d.Notes, par = d.Par, annule = d.Annule, motifAnnulation = d.MotifAnnulation, annulePar = d.AnnulePar,
    };
}
