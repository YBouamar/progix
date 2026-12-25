using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Application;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record EtapeZoneInput(string? Remarque);
public record BesoinZoneInput(Guid ArticleId, decimal Quantite);
public record LotZoneInput(Guid LotId, decimal Quantite);
public record DatePrevueInput(DateOnly? Date);

/// <summary>
/// Suivi des projets hors post-tension (lot 4 BECOMAR, étape 2) : chaque zone (dalle) avance dans les étapes actives de l'activité du projet,
/// dans l'ordre. Une étape simple se fait par un clic de qui la réalise, après dépôt du document exigé ; elle se défait à rebours.
/// </summary>
public static class SuiviActiviteEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/suivi-activite").WithTags("Projets - suivi par activité").RequireAuthorization();

        g.MapGet("/", async (Guid id, ProjetsDbContext db, IFichiersLookup fichiers, IUtilisateursLookup users, ILotsProductionLookup production, ClaimsPrincipal user) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Activite == Activites.PostTension) return ProjetsEndpoints.Conflit("Ce projet suit les 11 étapes de la post-tension.");
            var activite = await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite);
            var etapes = activite.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            var lignes = await LignesAsync(db, dalles.Select(d => d.Id).ToList(), etapes);
            var noms = (await users.FonctionsAsync()).ToDictionary(f => f.Code, f => f.Label);
            var fonction = user.FindFirstValue(ClaimTypes.Role);
            var dalleIds = dalles.Select(d => d.Id).ToList();
            var besoins = await db.BesoinsZone.AsNoTracking().Where(b => dalleIds.Contains(b.DalleId)).ToListAsync();
            var lots = await db.LotsZone.AsNoTracking().Where(l => dalleIds.Contains(l.DalleId)).OrderBy(l => l.CreatedAt).ToListAsync();
            var fab = etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Fabrication);
            var enCharge = activite.Prestation && await EnChargeAsync(db, p.Id, user);
            bool Peut(EtapeActivite e) => activite.Prestation ? SuiviActivite.PeutRealiserPrestation(fonction, user.AAccesComplet(), enCharge) : SuiviActivite.PeutRealiser(e, fonction, user.AAccesComplet());
            var pose = etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Pose);
            var peutPoser = pose is not null && await PeutPoserAsync(db, pose, p.Id, user);
            var gereFab = fab is not null && !p.Supprime && SuiviActivite.PeutRealiser(fab, fonction, user.AAccesComplet());
            var zones = new List<object>();
            foreach (var d in dalles)
            {
                var faites = lignes.Where(l => l.DalleId == d.Id && l.Fait).Select(l => l.EtapeActiviteId).ToHashSet();
                var prochaine = SuiviActivite.Prochaine(etapes, faites);
                var detail = new List<object>();
                foreach (var e in etapes)
                {
                    var l = lignes.First(x => x.DalleId == d.Id && x.EtapeActiviteId == e.Id);
                    detail.Add(new
                    {
                        etapeZoneId = l.Id, etapeId = e.Id, fait = l.Fait, faitPar = l.FaitPar, faitLe = l.FaitLe, remarque = l.Remarque,
                        forcee = l.Forcee, forceePar = l.ForceePar, forceeLe = l.ForceeLe, motifForcage = l.MotifForcage,
                        peutForcer = prochaine?.Id == e.Id && !p.Supprime && !p.Bloque && user.Peut(Droits.EtapeForcage),
                        documents = SuiviActivite.DocumentExige(e) is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, l.Id),
                        courante = prochaine?.Id == e.Id, peutRealiser = prochaine?.Id == e.Id && !p.Supprime
                            && (e.Nature == NaturesEtape.Pose ? peutPoser : Peut(e)),
                    });
                }
                // Fabrication : quantités prévues par article et lots rattachés ; ce que la personne peut y faire.
                object? fabrication = null;
                if (fab is not null)
                {
                    var bz = besoins.Where(b => b.DalleId == d.Id).OrderBy(b => b.Designation).ToList();
                    var lz = lots.Where(l => l.DalleId == d.Id).ToList();
                    var fabFaite = faites.Contains(fab.Id);
                    var apres = etapes.Any(e => e.Ordre > fab.Ordre && faites.Contains(e.Id));
                    fabrication = new
                    {
                        besoins = bz.Select(b => new { articleId = b.ArticleId, designation = b.Designation, unite = b.Unite, quantite = b.Quantite, rattache = lz.Where(l => l.ArticleId == b.ArticleId).Sum(l => l.Quantite) }),
                        lots = lz.Select(l => new { id = l.Id, lotId = l.LotId, numeroLot = l.NumeroLot, designation = l.Designation, unite = l.Unite, quantite = l.Quantite, par = l.Par, le = l.CreatedAt }),
                        peutPrevoir = gereFab && !fabFaite, peutRattacher = gereFab && prochaine?.Id == fab.Id, peutRetirer = gereFab && !apres,
                    };
                }
                zones.Add(new
                {
                    dalleId = d.Id, fabrication, datePrevue = d.DatePrevue, reference = $"{p.Code}-{d.Suffixe}", emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))), lieu = d.Emplacement, detail = d.Detail,
                    surface = d.Surface, faites = etapes.Count(e => faites.Contains(e.Id)), total = etapes.Count, courante = prochaine?.Libelle, etapes = detail,
                });
            }
            return Results.Ok(new
            {
                activite = new { code = activite.Code, libelle = activite.Libelle, prestation = activite.Prestation },
                peutPlanifier = activite.Prestation && !p.Supprime && user.Peut(Droits.Dalles, Droits.Modification),
                // Bon d'intervention (lot 5) : responsable administratif, ingénieur en charge, chef de projet ou directeur.
                peutEmettreBon = activite.Prestation && !p.Supprime && !p.Bloque && (user.AAccesComplet() || enCharge || fonction is Roles.ChefProjet or Roles.ResponsableAdministratif),
                etapes = etapes.Select(e => new { id = e.Id, libelle = e.Libelle, nature = e.Nature, onglet = SuiviActivite.DansChantier(activite.Prestation, etapes, e) ? "chantier" : "execution", documentExige = SuiviActivite.DocumentExige(e), fonctions = e.Fonctions.Select(f => noms.GetValueOrDefault(f, f)) }),
                zones, peutDefaire = !p.Supprime && user.Peut(Droits.EtapeDeverrouillage),
                articles = fab is null ? [] : (await production.ArticlesProduitsAsync()).Where(a => activite.ArticleIds.Contains(a.Id))
                    .Select(a => new { id = a.Id, code = a.Code, designation = a.Designation, unite = a.Unite }).ToList<object>(),
            });
        });

        // Date d'intervention prévue sur une zone d'un projet de service (lot 5) ; vide pour l'effacer.
        g.MapPut("/zones/{dalleId:guid}/date", async (Guid id, Guid dalleId, DatePrevueInput input, ProjetsDbContext db) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == dalleId && x.ProjetId == id);
            if (p is null || d is null) return Results.NotFound();
            if (p.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (!await db.Activites.AnyAsync(a => a.Code == p.Activite && a.Prestation)) return ProjetsEndpoints.Conflit("La date d'intervention concerne les projets de service.");
            d.DatePrevue = input.Date; d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { dalleId, datePrevue = d.DatePrevue });
        }).Exige(Droits.Dalles, Droits.Modification);

        // Lots que l'on peut rattacher : articles de l'activité, conformes aux essais, avec une quantité encore libre.
        g.MapGet("/lots-disponibles", async (Guid id, ProjetsDbContext db, ILotsProductionLookup production) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var activite = await db.Activites.AsNoTracking().FirstOrDefaultAsync(a => a.Code == p.Activite);
            if (activite is null || p.Activite == Activites.PostTension) return ProjetsEndpoints.Conflit("Ce projet suit les 11 étapes de la post-tension.");
            var lots = await production.LotsAsync(activite.ArticleIds);
            var ids = lots.Select(l => l.Id).ToList();
            var pris = await db.LotsZone.AsNoTracking().Where(l => ids.Contains(l.LotId)).GroupBy(l => l.LotId).Select(x => new { x.Key, Q = x.Sum(l => l.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
            return Results.Ok(lots.Where(l => l.Statut == FabricationZone.Conforme)
                .Select(l => new { id = l.Id, numeroLot = l.NumeroLot, articleId = l.ArticleId, designation = l.Designation, unite = l.Unite, date = l.DateProduction, disponible = FabricationZone.Disponible(l.QuantiteBonne, pris.GetValueOrDefault(l.Id)) })
                .Where(l => l.disponible > 0));
        });

        // Quantité prévue d'un article pour une zone (0 la retire), tant que la fabrication de la zone n'est pas faite.
        g.MapPut("/zones/{dalleId:guid}/besoins", async (Guid id, Guid dalleId, BesoinZoneInput input, ProjetsDbContext db, ILotsProductionLookup production, ClaimsPrincipal user) =>
        {
            var c = await ContexteFabricationAsync(db, id, dalleId, user);
            if (c.Refus is not null) return c.Refus;
            if (c.Faites.Contains(c.Fab!.Id)) return ProjetsEndpoints.Conflit($"« {c.Fab.Libelle} » est faite pour cette zone : retirez d'abord un lot pour changer les quantités prévues.");
            if (!c.Activite!.ArticleIds.Contains(input.ArticleId)) return ProjetsEndpoints.Conflit("Cet article n'est pas lié à l'activité du projet (Paramétrage, « Activités et étapes »).");
            var article = (await production.ArticlesProduitsAsync()).FirstOrDefault(a => a.Id == input.ArticleId);
            if (article is null) return ProjetsEndpoints.Conflit("Article introuvable.");
            var besoin = await db.BesoinsZone.FirstOrDefaultAsync(b => b.DalleId == dalleId && b.ArticleId == input.ArticleId);
            var rattache = await db.LotsZone.Where(l => l.DalleId == dalleId && l.ArticleId == input.ArticleId).SumAsync(l => (decimal?)l.Quantite) ?? 0;
            if (FabricationZone.RefusBesoin(article.Designation, article.Unite, input.Quantite, rattache) is { } refus) return ProjetsEndpoints.Conflit(refus);
            if (input.Quantite == 0) { if (besoin is not null) db.BesoinsZone.Remove(besoin); }
            else
            {
                if (besoin is null) db.BesoinsZone.Add(besoin = new BesoinZone { DalleId = dalleId, ArticleId = article.Id });
                besoin.Designation = article.Designation; besoin.Unite = article.Unite; besoin.Quantite = input.Quantite; besoin.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
            await RecalculerAsync(db, dalleId, c.Etapes, user);
            return Results.Ok(new { dalleId });
        });

        // Rattachement d'un lot conforme à la zone, quand la fabrication est son étape courante ; elle se fait seule quand tout est couvert.
        g.MapPost("/zones/{dalleId:guid}/lots", async (Guid id, Guid dalleId, LotZoneInput input, ProjetsDbContext db, ILotsProductionLookup production, ClaimsPrincipal user) =>
        {
            var c = await ContexteFabricationAsync(db, id, dalleId, user);
            if (c.Refus is not null) return c.Refus;
            var prochaine = SuiviActivite.Prochaine(c.Etapes, c.Faites);
            if (prochaine?.Id != c.Fab!.Id)
                return ProjetsEndpoints.Conflit(prochaine is null || c.Faites.Contains(c.Fab.Id) ? $"« {c.Fab.Libelle} » est déjà faite pour cette zone." : $"Les étapes se font dans l'ordre : réalisez d'abord « {prochaine.Libelle} ».");
            var lot = await production.LotAsync(input.LotId);
            if (lot is null) return ProjetsEndpoints.Conflit("Lot introuvable ou annulé.");
            var besoin = await db.BesoinsZone.AsNoTracking().FirstOrDefaultAsync(b => b.DalleId == dalleId && b.ArticleId == lot.ArticleId);
            var dejaZone = await db.LotsZone.Where(l => l.DalleId == dalleId && l.ArticleId == lot.ArticleId).SumAsync(l => (decimal?)l.Quantite) ?? 0;
            var dejaLot = await db.LotsZone.Where(l => l.LotId == lot.Id).SumAsync(l => (decimal?)l.Quantite) ?? 0;
            if (FabricationZone.RefusRattachement(lot, c.Activite!.ArticleIds, besoin, dejaZone, FabricationZone.Disponible(lot.QuantiteBonne, dejaLot), input.Quantite) is { } refus)
                return ProjetsEndpoints.Conflit(refus);
            db.LotsZone.Add(new LotZone
            {
                DalleId = dalleId, LotId = lot.Id, NumeroLot = lot.NumeroLot, ArticleId = lot.ArticleId, Designation = lot.Designation, Unite = lot.Unite,
                Quantite = input.Quantite, Par = user.UserName(),
            });
            await db.SaveChangesAsync();
            await RecalculerAsync(db, dalleId, c.Etapes, user);
            return Results.Ok(new { dalleId });
        });

        // Retrait d'un lot de la zone, tant qu'aucune étape après la fabrication n'est faite ; la fabrication redevient à faire si elle l'était.
        g.MapDelete("/zones/{dalleId:guid}/lots/{lzid:guid}", async (Guid id, Guid dalleId, Guid lzid, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var c = await ContexteFabricationAsync(db, id, dalleId, user);
            if (c.Refus is not null) return c.Refus;
            var lz = await db.LotsZone.FirstOrDefaultAsync(l => l.Id == lzid && l.DalleId == dalleId);
            if (lz is null) return Results.NotFound();
            if (c.Etapes.FirstOrDefault(e => e.Ordre > c.Fab!.Ordre && c.Faites.Contains(e.Id)) is { } suite)
                return ProjetsEndpoints.Conflit($"« {suite.Libelle} » est déjà faite pour cette zone : le lot ne se retire plus.");
            var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == dalleId);
            db.Remarques.Add(new Remarque
            {
                ProjetId = id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Lot {lz.NumeroLot} ({lz.Quantite:0.####} {lz.Unite} de {lz.Designation}) retiré de la zone {dalle.Citer(c.Projet!.Code)}.",
            });
            db.LotsZone.Remove(lz);
            await db.SaveChangesAsync();
            await RecalculerAsync(db, dalleId, c.Etapes, user);
            return Results.Ok(new { dalleId });
        });

        g.MapPost("/{ezid:guid}/faire", async (Guid id, Guid ezid, EtapeZoneInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var (p, ez, etapes, refusCtx) = await ContexteAsync(db, id, ezid);
            if (refusCtx is not null) return refusCtx;
            var etape = etapes.First(e => e.Id == ez!.EtapeActiviteId);
            var faites = await FaitesAsync(db, ez!.DalleId);
            var documents = SuiviActivite.DocumentExige(etape) is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, ez.Id);
            var prestation = await db.Activites.AsNoTracking().AnyAsync(a => a.Code == p!.Activite && a.Prestation);
            var peut = etape.Nature == NaturesEtape.Pose ? await PeutPoserAsync(db, etape, p!.Id, user)
                : prestation ? SuiviActivite.PeutRealiserPrestation(user.FindFirstValue(ClaimTypes.Role), user.AAccesComplet(), await EnChargeAsync(db, p!.Id, user))
                : SuiviActivite.PeutRealiser(etape, user.FindFirstValue(ClaimTypes.Role), user.AAccesComplet());
            if (!peut && prestation)
                return ProjetsEndpoints.Conflit("Projet de service : l'ingénieur en charge du projet (équipe du projet) pilote l'opération et réalise ses étapes.");
            if (SuiviActivite.Refus(etape, SuiviActivite.Prochaine(etapes, faites), peut, documents) is { } refus) return ProjetsEndpoints.Conflit(refus);
            ez.FaitLe = DateTime.UtcNow; ez.FaitPar = user.UserName(); ez.Remarque = string.IsNullOrWhiteSpace(input.Remarque) ? null : input.Remarque.Trim();
            ez.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            // La fabrication qui suit peut être déjà couverte par des lots : elle se fait alors seule.
            await RecalculerAsync(db, ez.DalleId, etapes, user);
            return Results.Ok(new { id = ez.Id });
        });

        // Forçage (décidé le 2026-12-17) : l'étape en cours de la zone est faite sans ses préalables (document, fonction, lots, bon),
        // motif obligatoire, tracé sur l'étape et dans la messagerie du projet.
        g.MapPost("/{ezid:guid}/forcer", async (Guid id, Guid ezid, MotifInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var (p, ez, etapes, refusCtx) = await ContexteAsync(db, id, ezid);
            if (refusCtx is not null) return refusCtx;
            var etape = etapes.First(e => e.Id == ez!.EtapeActiviteId);
            if (SuiviActivite.RefusForcage(etape, SuiviActivite.Prochaine(etapes, await FaitesAsync(db, ez!.DalleId)), input.Motif) is { } refus)
                return ProjetsEndpoints.Conflit(refus);
            var motif = input.Motif!.Trim();
            var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == ez.DalleId);
            var maintenant = DateTime.UtcNow;
            ez.FaitLe = maintenant; ez.FaitPar = user.UserName(); ez.Remarque = $"Étape forcée. Motif : {motif}";
            if (ez.Remarque.Length > 1000) ez.Remarque = ez.Remarque[..997] + "...";
            ez.ForceeLe = maintenant; ez.ForceePar = user.UserName(); ez.MotifForcage = motif; ez.UpdatedAt = maintenant;
            db.Remarques.Add(new Remarque
            {
                ProjetId = p!.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Étape « {etape.Libelle} » forcée sur {p.Code}-{dalle.Suffixe}. Motif : {motif}",
            });
            await db.SaveChangesAsync();
            return Results.Ok(new { id = ez.Id });
        }).Exige(Droits.EtapeForcage);

        // Retour en arrière : la dernière étape faite de la zone se défait, avec un motif tracé dans la messagerie du projet.
        g.MapPost("/{ezid:guid}/defaire", async (Guid id, Guid ezid, MotifInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var (p, ez, etapes, refusCtx) = await ContexteAsync(db, id, ezid);
            if (refusCtx is not null) return refusCtx;
            if (string.IsNullOrWhiteSpace(input.Motif)) return ProjetsEndpoints.Conflit("Le motif du retour en arrière est obligatoire.");
            var etape = etapes.First(e => e.Id == ez!.EtapeActiviteId);
            if (SuiviActivite.Derniere(etapes, await FaitesAsync(db, ez!.DalleId)) is not { } derniere || derniere.Id != etape.Id)
                return ProjetsEndpoints.Conflit("Seule la dernière étape faite de la zone se défait.");
            // Une étape forcée se défait toujours ici, quelle que soit sa nature : rien d'autre ne la porte (ni lot, ni bon).
            if (!ez.Forcee && etape.Nature == NaturesEtape.Fabrication) return ProjetsEndpoints.Conflit($"« {etape.Libelle} » se défait en retirant un lot de la zone.");
            if (!ez.Forcee && etape.Nature is not NaturesEtape.Simple and not NaturesEtape.Pose) return ProjetsEndpoints.Conflit($"« {etape.Libelle} » ne se défait pas ici.");
            var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == ez.DalleId);
            db.Remarques.Add(new Remarque
            {
                ProjetId = p!.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Étape « {etape.Libelle} » défaite sur {dalle.Citer(p.Code)} (faite le {ez.FaitLe:dd/MM/yyyy} par {ez.FaitPar}). Motif : {input.Motif.Trim()}",
            });
            ez.FaitLe = null; ez.FaitPar = null; ez.Remarque = null; ez.ForceeLe = null; ez.ForceePar = null; ez.MotifForcage = null; ez.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = ez.Id });
        }).Exige(Droits.EtapeDeverrouillage);
    }

    /// <summary>Lignes d'avancement des zones pour les étapes actives, créées au besoin (zone ou étape nouvelle).</summary>
    private static async Task<List<EtapeZone>> LignesAsync(ProjetsDbContext db, List<Guid> dalles, List<EtapeActivite> etapes)
    {
        var lignes = await db.EtapesZone.Where(l => dalles.Contains(l.DalleId)).ToListAsync();
        var nouvelles = dalles.SelectMany(d => etapes.Where(e => !lignes.Any(l => l.DalleId == d && l.EtapeActiviteId == e.Id))
            .Select(e => new EtapeZone { DalleId = d, EtapeActiviteId = e.Id })).ToList();
        if (nouvelles.Count > 0)
        {
            db.EtapesZone.AddRange(nouvelles);
            await db.SaveChangesAsync();
            lignes.AddRange(nouvelles);
        }
        return lignes;
    }

    /// <summary>
    /// Étape de fabrication de la zone mise à jour d'après ses lots : faite quand ils couvrent les quantités prévues et qu'elle est l'étape courante,
    /// défaite quand ils ne les couvrent plus.
    /// </summary>
    private static async Task RecalculerAsync(ProjetsDbContext db, Guid dalleId, List<EtapeActivite> etapes, ClaimsPrincipal user)
    {
        if (etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Fabrication) is not { } fab) return;
        var ez = await db.EtapesZone.FirstOrDefaultAsync(l => l.DalleId == dalleId && l.EtapeActiviteId == fab.Id);
        if (ez is null) return;
        var besoins = await db.BesoinsZone.AsNoTracking().Where(b => b.DalleId == dalleId).ToListAsync();
        var lots = await db.LotsZone.AsNoTracking().Where(l => l.DalleId == dalleId).ToListAsync();
        var couverte = FabricationZone.Couverte(besoins, lots);
        if (couverte && !ez.Fait && SuiviActivite.Prochaine(etapes, await FaitesAsync(db, dalleId))?.Id == fab.Id)
        {
            ez.FaitLe = DateTime.UtcNow; ez.FaitPar = user.UserName();
            ez.Remarque = "Lots : " + string.Join(", ", lots.GroupBy(l => (l.NumeroLot, l.Unite)).Select(g => $"{g.Key.NumeroLot} ({g.Sum(l => l.Quantite):0.####} {g.Key.Unite})"));
            if (ez.Remarque.Length > 1000) ez.Remarque = ez.Remarque[..997] + "...";
        }
        // Une fabrication forcée (2026-12-17) ne dépend pas des lots : elle ne se défait qu'à la main.
        else if (!couverte && ez.Fait && !ez.Forcee) { ez.FaitLe = null; ez.FaitPar = null; ez.Remarque = null; }
        else return;
        ez.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Vrai si la personne est l'ingénieur en charge du projet (ingénieur de réalisation affecté à l'équipe), qui pilote les services (lot 5).</summary>
    internal static Task<bool> EnChargeAsync(ProjetsDbContext db, Guid projetId, ClaimsPrincipal user)
    {
        var moi = user.UserId();
        return db.Affectations.AnyAsync(a => a.ProjetId == projetId && a.UserId == moi && a.Fin == null && a.Fonction == Fonctions.Ingenieur);
    }

    /// <summary>Pose : la fonction réalise l'étape et, pour un chef de chantier ou de région, suit le chantier du projet.</summary>
    internal static async Task<bool> PeutPoserAsync(ProjetsDbContext db, EtapeActivite etape, Guid projetId, ClaimsPrincipal user) =>
        SuiviActivite.PeutPoser(etape, user.FindFirstValue(ClaimTypes.Role), user.AAccesComplet(), user.Peut(Droits.ChantierAffectation),
            await PerimetreChantier.Projets(db, user.UserId()).AnyAsync(x => x == projetId));

    private record ContexteFabrication(Projet? Projet, Activite? Activite, List<EtapeActivite> Etapes, EtapeActivite? Fab, HashSet<Guid> Faites, IResult? Refus);

    /// <summary>Projet, activité et étape de fabrication d'une zone, avec le refus éventuel (projet en lecture seule, fonction, pas de fabrication).</summary>
    private static async Task<ContexteFabrication> ContexteFabricationAsync(ProjetsDbContext db, Guid projet, Guid dalleId, ClaimsPrincipal user)
    {
        ContexteFabrication Refus(IResult r) => new(null, null, [], null, [], r);
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == projet);
        if (p is null || !await db.Dalles.AnyAsync(d => d.Id == dalleId && d.ProjetId == projet)) return Refus(Results.NotFound());
        if (p.Activite == Activites.PostTension) return Refus(ProjetsEndpoints.Conflit("Ce projet suit les 11 étapes de la post-tension."));
        if (p.Supprime) return Refus(ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule."));
        if (p.Bloque) return Refus(ProjetsEndpoints.Conflit("Le projet est bloqué : son suivi est suspendu."));
        var activite = await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite);
        var etapes = activite.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
        var fab = etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Fabrication);
        if (fab is null) return Refus(ProjetsEndpoints.Conflit($"L'activité « {activite.Libelle} » n'a pas d'étape de fabrication active."));
        if (!SuiviActivite.PeutRealiser(fab, user.FindFirstValue(ClaimTypes.Role), user.AAccesComplet()))
            return Refus(ProjetsEndpoints.Conflit($"Votre fonction ne réalise pas l'étape « {fab.Libelle} »."));
        await LignesAsync(db, [dalleId], etapes);
        return new(p, activite, etapes, fab, await FaitesAsync(db, dalleId), null);
    }

    private static async Task<HashSet<Guid>> FaitesAsync(ProjetsDbContext db, Guid dalle) =>
        (await db.EtapesZone.AsNoTracking().Where(l => l.DalleId == dalle && l.FaitLe != null).Select(l => l.EtapeActiviteId).ToListAsync()).ToHashSet();

    private static async Task<(Projet? Projet, EtapeZone? Ligne, List<EtapeActivite> Etapes, IResult? Refus)> ContexteAsync(ProjetsDbContext db, Guid projet, Guid ligne)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == projet);
        if (p is null) return (null, null, [], Results.NotFound());
        if (p.Supprime) return (p, null, [], ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule."));
        if (p.Bloque) return (p, null, [], ProjetsEndpoints.Conflit("Le projet est bloqué : son suivi est suspendu."));
        var ez = await db.EtapesZone.FirstOrDefaultAsync(x => x.Id == ligne);
        if (ez is null || !await db.Dalles.AnyAsync(d => d.Id == ez.DalleId && d.ProjetId == projet)) return (p, null, [], Results.NotFound());
        var activite = await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite);
        var etapes = activite.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
        if (etapes.All(e => e.Id != ez.EtapeActiviteId)) return (p, null, [], ProjetsEndpoints.Conflit("Cette étape n'est plus active dans l'activité du projet."));
        return (p, ez, etapes, null);
    }
}
