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
public record TypeEssaiInput(string? Nom, string? Unite, int? AgeJours, decimal? Minimum, decimal? Maximum, List<Guid>? CategorieIds, bool? Actif);
public record EssaiInput(Guid TypeEssaiId, DateOnly? Date, decimal? Valeur, bool? Conforme, string? Notes);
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

        // Types d'essais du laboratoire : lisibles par qui consulte la production, réglés dans la configuration.
        g.MapGet("/types-essais", async (NegoceDbContext db) =>
        {
            var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Libelle);
            var utilises = await db.EssaisLot.AsNoTracking().Select(e => e.TypeEssaiId).Distinct().ToListAsync();
            return Results.Ok((await db.TypesEssai.AsNoTracking().OrderBy(t => t.Ordre).ThenBy(t => t.Nom).ToListAsync()).Select(t => new
            {
                id = t.Id, nom = t.Nom, unite = t.Unite, ageJours = t.AgeJours, minimum = t.Minimum, maximum = t.Maximum, actif = t.Actif, ordre = t.Ordre,
                categorieIds = t.CategorieIds, categories = t.CategorieIds.Where(categories.ContainsKey).Select(c => categories[c]).ToList(), utilise = utilises.Contains(t.Id),
            }));
        });

        g.MapPost("/types-essais", async (TypeEssaiInput input, NegoceDbContext db) =>
        {
            var t = new TypeEssai { Ordre = (await db.TypesEssai.MaxAsync(x => (int?)x.Ordre) ?? 0) + 1 };
            if (await AppliquerType(t, input, db) is { } erreur) return erreur;
            db.TypesEssai.Add(t);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = t.Id });
        });

        // Modifier un type ne change pas les essais déjà saisis : chacun garde le nom, l'unité et les bornes de son jour.
        g.MapPut("/types-essais/{id:guid}", async (Guid id, TypeEssaiInput input, NegoceDbContext db) =>
        {
            var t = await db.TypesEssai.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (await AppliquerType(t, input, db) is { } erreur) return erreur;
            t.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id });
        });

        g.MapDelete("/types-essais/{id:guid}", async (Guid id, NegoceDbContext db) =>
        {
            var t = await db.TypesEssai.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            if (await db.EssaisLot.AnyAsync(e => e.TypeEssaiId == id)) return Conflit("Ce type a déjà des essais : désactivez-le plutôt.");
            db.TypesEssai.Remove(t);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/declarations/{id:guid}", async (Guid id, NegoceDbContext db, ILotsRattaches rattaches) =>
        {
            var d = await db.DeclarationsProduction.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var essais = await db.EssaisLot.AsNoTracking().Where(e => e.DeclarationId == id).OrderBy(e => e.DateEssai).ThenBy(e => e.CreatedAt).ToListAsync();
            var article = await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == d.ArticleId);
            var detail = Dto(d, essais);
            return Results.Ok(new
            {
                declaration = detail, categorieId = article?.CategorieId,
                // Zones de projets (autres activités) auxquelles le lot est rattaché.
                rattachements = (await rattaches.RattachementsAsync(id)).Select(r => new { projetId = r.ProjetId, zone = r.Zone, quantite = r.Quantite }),
                essais = essais.Select(e => new
                {
                    id = e.Id, typeEssaiId = e.TypeEssaiId, type = e.TypeNom, unite = e.Unite, minimum = e.Minimum, maximum = e.Maximum, date = e.DateEssai, ageJours = e.AgeJours,
                    valeur = e.Valeur, conforme = e.Conforme, notes = e.Notes, par = e.Par, annule = e.Annule, motifAnnulation = e.MotifAnnulation,
                }),
            });
        });

        // Essai du laboratoire sur un lot : la conformité se calcule avec les bornes du type, sinon le laboratoire la saisit.
        g.MapPost("/declarations/{id:guid}/essais", async (Guid id, EssaiInput input, NegoceDbContext db, ILotsRattaches rattaches, ClaimsPrincipal user) =>
        {
            var d = await db.DeclarationsProduction.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Annule) return Conflit("Cette déclaration est annulée.");
            var type = await db.TypesEssai.AsNoTracking().FirstOrDefaultAsync(t => t.Id == input.TypeEssaiId);
            if (type is null) return Invalide("typeEssaiId", "Type d'essai introuvable.");
            if (!type.Actif) return Conflit($"Le type d'essai « {type.Nom} » est désactivé.");
            var categorie = await db.Articles.AsNoTracking().Where(a => a.Id == d.ArticleId).Select(a => a.CategorieId).FirstOrDefaultAsync();
            if (!Essais.SAppliqueA(type, categorie)) return Conflit($"« {type.Nom} » ne s'applique pas à « {d.Designation} ».");
            var date = input.Date ?? DateOnly.FromDateTime(DateTime.Today);
            if (date > DateOnly.FromDateTime(DateTime.Today)) return Conflit("La date de l'essai ne peut pas être dans le futur.");
            if (date < d.DateProduction) return Conflit($"L'essai ne peut pas précéder la production du lot ({d.DateProduction:dd/MM/yyyy}).");
            var (conforme, refus) = Essais.Evaluer(type, input.Valeur, input.Conforme);
            if (refus is not null) return Conflit(refus);
            // Un lot rattaché à une zone de projet ne peut plus recevoir d'essai non conforme (décidé le 2026-12-12).
            if (conforme == false && (await rattaches.RattachementsAsync(d.Id)).FirstOrDefault() is { } r)
                return Conflit($"Le lot {d.NumeroLot} est rattaché à la zone {r.Zone} : un essai non conforme ne peut pas y être saisi.");
            var e = new EssaiLot
            {
                DeclarationId = d.Id, TypeEssaiId = type.Id, TypeNom = type.Nom, Unite = type.Unite, Minimum = type.Minimum, Maximum = type.Maximum, DateEssai = date,
                AgeJours = date.DayNumber - d.DateProduction.DayNumber, Valeur = input.Valeur, Conforme = conforme!.Value,
                Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(), Par = user.UserName(),
            };
            db.EssaisLot.Add(e);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = e.Id, conforme = e.Conforme });
        });

        // Un essai ne se modifie pas : il s'annule avec un motif, puis se saisit de nouveau.
        g.MapPost("/essais/{id:guid}/annuler", async (Guid id, MotifInput input, NegoceDbContext db, ILotsRattaches rattaches, ClaimsPrincipal user) =>
        {
            var e = await db.EssaisLot.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (e.Annule) return Conflit("Cet essai est déjà annulé.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            // Un lot rattaché à une zone reste conforme : l'annulation qui lui ferait perdre ce statut est refusée.
            var autres = await db.EssaisLot.AsNoTracking().Where(x => x.DeclarationId == e.DeclarationId && x.Id != id).ToListAsync();
            if (Essais.Statut(autres) != Essais.Conforme && (await rattaches.RattachementsAsync(e.DeclarationId)).FirstOrDefault() is { } r)
                return Conflit($"Ce lot est rattaché à la zone {r.Zone} : sans cet essai, il ne serait plus conforme. Retirez d'abord le lot de la zone.");
            e.Annule = true; e.MotifAnnulation = input.Motif.Trim(); e.AnnulePar = user.UserName(); e.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id });
        }).Exige(Droits.ProductionEssais, Droits.Suppression);

        g.MapGet("/declarations", async (DateOnly? du, DateOnly? au, Guid? articleId, Guid? ligneId, string? recherche, NegoceDbContext db) =>
        {
            var q = db.DeclarationsProduction.AsNoTracking();
            if (du is { } d1) q = q.Where(d => d.DateProduction >= d1);
            if (au is { } d2) q = q.Where(d => d.DateProduction <= d2);
            if (articleId is { } a) q = q.Where(d => d.ArticleId == a);
            if (ligneId is { } l) q = q.Where(d => d.LigneId == l);
            if (!string.IsNullOrWhiteSpace(recherche)) { var t = recherche.Trim().ToLower(); q = q.Where(d => d.Numero.ToLower().Contains(t) || d.NumeroLot.ToLower().Contains(t) || d.Designation.ToLower().Contains(t)); }
            var liste = await q.OrderByDescending(d => d.DateProduction).ThenByDescending(d => d.Numero).Take(500).ToListAsync();
            var ids = liste.Select(d => d.Id).ToList();
            var essais = (await db.EssaisLot.AsNoTracking().Where(e => ids.Contains(e.DeclarationId)).ToListAsync()).ToLookup(e => e.DeclarationId);
            return Results.Ok(liste.Select(d => Dto(d, essais[d.Id])));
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
        g.MapPost("/declarations/{id:guid}/annuler", async (Guid id, MotifInput input, NegoceDbContext db, GestionStock stock, ILotsRattaches rattaches, ClaimsPrincipal user) =>
        {
            var d = await db.DeclarationsProduction.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Annule) return Conflit("Cette déclaration est déjà annulée.");
            if ((await rattaches.RattachementsAsync(id)).FirstOrDefault() is { } r) return Conflit($"Ce lot est rattaché à la zone {r.Zone} : retirez-le d'abord de la zone.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            if (await db.EssaisLot.AnyAsync(e => e.DeclarationId == id && !e.Annule)) return Conflit("Ce lot a des essais du laboratoire : annulez-les d'abord.");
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

    private static async Task<IResult?> AppliquerType(TypeEssai t, TypeEssaiInput input, NegoceDbContext db)
    {
        var nom = (input.Nom ?? "").Trim();
        if (nom.Length == 0) return Invalide("nom", "Le nom du type d'essai est obligatoire.");
        if (await db.TypesEssai.AnyAsync(x => x.Nom == nom && x.Id != t.Id)) return Conflit("Un type d'essai porte déjà ce nom.");
        if (input.AgeJours is < 0) return Invalide("ageJours", "L'âge ne peut pas être négatif.");
        if (input.Minimum is { } min && input.Maximum is { } max && min > max) return Invalide("minimum", "Le minimum dépasse le maximum.");
        var categories = (input.CategorieIds ?? []).Distinct().ToList();
        if (categories.Count > 0 && await db.Categories.CountAsync(c => categories.Contains(c.Id)) != categories.Count) return Invalide("categorieIds", "Une catégorie est introuvable.");
        t.Nom = nom; t.Unite = string.IsNullOrWhiteSpace(input.Unite) ? null : input.Unite.Trim(); t.AgeJours = input.AgeJours;
        t.Minimum = input.Minimum; t.Maximum = input.Maximum; t.CategorieIds = categories; t.Actif = input.Actif ?? t.Actif;
        return null;
    }

    private static object Dto(DeclarationProduction d, IEnumerable<EssaiLot> essais) => new
    {
        statutLot = Essais.Statut(essais), statutLotLabel = Essais.LabelStatut(Essais.Statut(essais)), essais = essais.Count(e => !e.Annule),
        id = d.Id, numero = d.Numero, entite = d.Entite, date = d.DateProduction, ligneId = d.LigneId, ligne = d.LigneNom, articleId = d.ArticleId, code = d.Code,
        designation = d.Designation, unite = d.Unite, quantiteBonne = d.QuantiteBonne, quantiteRebut = d.QuantiteRebut, taux = Production.Taux(d.QuantiteBonne, d.QuantiteRebut),
        numeroLot = d.NumeroLot, notes = d.Notes, par = d.Par, annule = d.Annule, motifAnnulation = d.MotifAnnulation, annulePar = d.AnnulePar,
    };
}
