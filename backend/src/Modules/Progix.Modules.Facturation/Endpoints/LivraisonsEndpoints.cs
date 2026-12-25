using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

public record LivraisonInput(Guid ProjetId, DateOnly DateLivraison, List<Guid>? DalleIds);

public static class LivraisonsEndpoints
{
    /// <summary>Une dalle devient livrable dès que sa commande usine est préparée : étape 4 terminée.</summary>
    public const int EtapeCommandeUsine = 4;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/livraisons").WithTags("Livraisons").RequireAuthorization().Exige(Droits.Livraisons);

        g.MapGet("/", async (FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires,
            Guid? projetId, int? annee, string? q, string? entite, [AsParameters] FiltresLivraisons filtres, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = db.BonsLivraison.AsNoTracking();
            // Société : imposée par le contrôle des droits pour une personne d'une seule société.
            if (FiltresListe.Valeurs(entite) is { Length: > 0 } ents) query = query.Where(b => ents.Contains(b.Entite));
            if (projetId is Guid pid) query = query.Where(b => b.ProjetId == pid);
            query = await filtres.AppliquerAsync(query, projets, partenaires);
            if (annee is int a) query = query.Where(b => b.DateLivraison >= new DateOnly(a, 1, 1) && b.DateLivraison <= new DateOnly(a, 12, 31));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                var ids = await projets.RechercherAsync(q);
                query = query.Where(b => EF.Functions.ILike(b.Numero, like) || ids.Contains(b.ProjetId));
            }
            var total = await query.CountAsync();
            var rows = await query.Include(b => b.Lignes).OrderByDescending(b => b.DateLivraison).ThenByDescending(b => b.Numero)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            var infos = await projets.ProjetsAsync(rows.Select(r => r.ProjetId));
            var noms = await partenaires.NomsAsync(infos.Values.Select(p => p.ClientId));
            var factureIds = rows.Where(r => r.FactureId != null).Select(r => r.FactureId!.Value).ToList();
            var factures = await db.Factures.AsNoTracking().Where(f => factureIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Numero);
            return Results.Ok(new { items = rows.Select(b => Dto(b, infos.GetValueOrDefault(b.ProjetId), noms, b.FactureId is Guid fid ? factures.GetValueOrDefault(fid) : null)), total, page, pageSize });
        });

        // Dalles d'un projet avec leur situation de livraison, pour préparer un bon.
        g.MapGet("/dalles", async (Guid projetId, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ISuiviZones suivi) =>
        {
            var projet = await projets.ProjetAsync(projetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            var livrees = await (from l in db.LignesLivraison.AsNoTracking()
                                 join b in db.BonsLivraison.AsNoTracking() on l.BonLivraisonId equals b.Id
                                 where b.ProjetId == projetId
                                 select new { l.DalleId, b.Numero }).ToDictionaryAsync(x => x.DalleId, x => x.Numero);
            var client = (await partenaires.NomsAsync([projet.ClientId])).GetValueOrDefault(projet.ClientId, "");
            // Autres activités : une zone se livre quand la livraison est son étape courante (lot 4, étape 5).
            var zones = (await suivi.ZonesALivrerAsync(projetId))?.ToDictionary(z => z.DalleId);
            return Results.Ok(new
            {
                projetId = projet.Id, code = projet.Code, libelle = projet.Libelle, entite = projet.Entite, client,
                refus = Refus(projet),
                dalles = projet.Dalles.Select(d =>
                {
                    var bl = livrees.GetValueOrDefault(d.Id);
                    var zone = zones?.GetValueOrDefault(d.Id);
                    var prete = zone?.Livrable ?? d.EtapesFaites >= EtapeCommandeUsine;
                    return new
                    {
                        id = d.Id, reference = d.Reference, emplacement = d.Emplacement, surface = d.Surface, surfaceCommande = d.SurfaceCommande, surfaceExecution = SurfaceExecution(d),
                        livrable = bl is null && prete,
                        etat = bl is not null ? $"Déjà livrée · {bl}" : zone is not null ? zone.Etat : prete ? "Commande préparée" : "Commande non préparée",
                    };
                }),
            });
        });

        g.MapGet("/{id:guid}", async (Guid id, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires) =>
        {
            var b = await db.BonsLivraison.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            var infos = await projets.ProjetsAsync([b.ProjetId]);
            var noms = await partenaires.NomsAsync(infos.Values.Select(p => p.ClientId));
            return Results.Ok(Dto(b, infos.GetValueOrDefault(b.ProjetId), noms));
        });

        g.MapPost("/", (LivraisonInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ISuiviZones suivi, ILivraisonLots stock, IEnumerable<ISuiviAffaires> affaires, ILoggerFactory journaux, ClaimsPrincipal user) =>
            EmettreAsync(input, db, projets, partenaires, suivi, stock, user, affaires: affaires, journaux: journaux));

        // Bon d'intervention d'un projet de service (lot 5) : émis aussi par l'ingénieur en charge, qui n'a pas forcément les bons de livraison.
        app.MapPost("/api/interventions/bons", (LivraisonInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ISuiviZones suivi, ILivraisonLots stock, IEnumerable<ISuiviAffaires> affaires, ILoggerFactory journaux, ClaimsPrincipal user) =>
            EmettreAsync(input, db, projets, partenaires, suivi, stock, user, interventionSeulement: true, affaires: affaires, journaux: journaux)).WithTags("Livraisons").RequireAuthorization();
    }

    /// <summary>
    /// Émission d'un bon de livraison, ou d'un bon d'intervention pour un projet de service (lot 5, numéroté BI) : celui-ci est émis par le responsable
    /// administratif, l'ingénieur en charge du projet, le chef de projet ou le directeur (décidé le 2026-12-12).
    /// </summary>
    internal static async Task<IResult> EmettreAsync(LivraisonInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ISuiviZones suivi,
        ILivraisonLots stock, ClaimsPrincipal user, bool interventionSeulement = false, IEnumerable<ISuiviAffaires>? affaires = null, ILoggerFactory? journaux = null)
    {
            // Projet de l'autre société (compte limité à une société) : refus 403 commun à toutes les actions.
            var projet = await projets.ProjetAsync(input.ProjetId, avecDalles: true);
            if (user.RefusProjet(projet) is { } interdit) return interdit;
            if (projet is null) return Results.NotFound();
            if (Refus(projet) is { } refus) return Conflit(refus);
            if (interventionSeulement && !projet.Prestation) return Conflit("Le bon d'intervention concerne les projets de service.");
            if (projet.Prestation && !(user.AAccesComplet() || user.FindFirstValue(ClaimTypes.Role) is Roles.ChefProjet or Roles.ResponsableAdministratif
                    || await projets.IngenieurEnChargeAsync(projet.Id, user.UserId())))
                return Results.Json(new { message = "Le bon d'intervention est émis par le responsable administratif, l'ingénieur en charge du projet, le chef de projet ou le directeur." }, statusCode: StatusCodes.Status403Forbidden);
            var ids = (input.DalleIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Conflit("Sélectionnez au moins une dalle.");
            var dalles = projet.Dalles.Where(d => ids.Contains(d.Id)).ToList();
            if (dalles.Count != ids.Count) return Conflit("Une dalle sélectionnée n'appartient pas à ce projet.");
            var zones = (await suivi.ZonesALivrerAsync(projet.Id))?.ToDictionary(z => z.DalleId);
            if (zones is not null)
            {
                if (dalles.FirstOrDefault(d => zones.GetValueOrDefault(d.Id)?.Livrable != true) is { } pasPrete)
                    return Conflit($"La zone {NomDalle.Citer(pasPrete.Reference, pasPrete.Emplacement)} n'est pas prête à livrer ({zones.GetValueOrDefault(pasPrete.Id)?.Etat}).");
            }
            else if (dalles.FirstOrDefault(d => d.EtapesFaites < EtapeCommandeUsine) is { } pasPrete)
                return Conflit($"La commande usine de la dalle {NomDalle.Citer(pasPrete.Reference, pasPrete.Emplacement)} n'est pas encore préparée.");
            // Lots rattachés aux zones livrées : ils sortent du stock (cession automatique pour un projet d'AFRICA PT).
            var articles = zones is null ? [] : dalles.SelectMany(d => zones[d.Id].Articles).ToList();
            if (await stock.VerifierAsync(projet.Entite, articles) is { } refusStock) return Conflit(refusStock);
            if (await db.LignesLivraison.AnyAsync(l => ids.Contains(l.DalleId))) return Conflit("Une dalle sélectionnée figure déjà sur un bon de livraison.");
            // La surface facturée est celle de la dalle, même si les commandes usine en indiquent une autre (décision du 2026-11-22).
            // Le bon affiche la surface d'exécution (2026-12-17) : celle des commandes usine non annulées, celle de la dalle à défaut (zones sans commande).
            decimal Livree(DalleResume d) => d.Surface;

            await using var tx = await db.Database.BeginTransactionAsync();
            var annee = input.DateLivraison.Year;
            var b = new BonLivraison
            {
                Entite = projet.Entite, Intervention = projet.Prestation,
                Numero = projet.Prestation ? $"BI-{await db.NumeroSuivantAsync($"bi:{projet.Entite}:{annee}"):00000}-{annee}" : $"BL-{await db.NumeroSuivantAsync($"bl:{projet.Entite}:{annee}"):00000}-{annee}", ProjetId = projet.Id, DateLivraison = input.DateLivraison,
                EmisPar = user.UserName(), Surface = dalles.Sum(Livree), SurfaceExecution = dalles.Sum(SurfaceExecution),
                Lignes = dalles.Select((d, i) => new LigneLivraison { DalleId = d.Id, Ordre = i, Reference = d.Reference, Emplacement = d.Emplacement, Surface = Livree(d), SurfaceExecution = SurfaceExecution(d) }).ToList(),
            };
            if (articles.Count > 0 && await stock.LivrerAsync(projet, b.Numero, input.DateLivraison, articles, user.UserName()) is { } refusSortie)
                return Conflit(refusSortie);
            db.BonsLivraison.Add(b);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (zones is not null) await suivi.MarquerLivreesAsync(projet.Id, ids, b.Numero, user.UserName());
            // Activité commerciale : les affaires liées au projet se recalculent (concrétisée quand toutes les dalles commandées sont livrées, D16).
            // Après l'enregistrement, jeton neutre ; une panne est journalisée sans faire échouer le bon.
            foreach (var a in affaires ?? [])
                try { await a.PieceChangeeAsync(new EvenementPiece(SourcesPieces.Projets, TypesPiece.BonLivraison, projet.Id, b.Id, EvenementsPiece.Livre), CancellationToken.None); }
                catch (Exception ex) { journaux?.CreateLogger("Progix.Facturation").LogWarning(ex, "Suivi des affaires en échec pour le bon {Bon} : recalcul à la lecture.", b.Numero); }
            var noms = await partenaires.NomsAsync([projet.ClientId]);
            return Results.Ok(Dto(b, projet, noms));
    }

    /// <summary>Surface d'exécution d'une dalle : surface totale de ses commandes usine non annulées, sinon celle de la dalle.</summary>
    internal static decimal SurfaceExecution(DalleResume d) => d.SurfaceCommande is > 0 ? d.SurfaceCommande.Value : d.Surface;

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    private static string? Refus(ProjetResume p) =>
        p.Supprime ? "Un projet supprimé est en lecture seule." : p.Bloque ? "Projet bloqué : les livraisons sont suspendues." : null;

    private static object Dto(BonLivraison b, ProjetResume? p, IReadOnlyDictionary<Guid, string> noms, string? facture = null) => new
    {
        id = b.Id, numero = b.Numero, ancienNumero = b.AncienNumero, dateLivraison = b.DateLivraison, projetId = b.ProjetId, projetCode = p?.Code, projet = p?.Libelle,
        entite = b.Entite, intervention = b.Intervention, client = p is null ? "" : noms.GetValueOrDefault(p.ClientId, ""), surface = b.SurfaceAffichee, surfaceFacturable = b.Surface, emisPar = b.EmisPar, emisLe = b.CreatedAt, signePar = b.SignePar, signeLe = b.SigneLe,
        facture,
        dalles = b.Lignes.OrderBy(l => l.Ordre).Select(l => new { dalleId = l.DalleId, reference = l.Reference, emplacement = l.Emplacement, surface = l.SurfaceAffichee, surfaceFacturable = l.Surface }),
    };
}
