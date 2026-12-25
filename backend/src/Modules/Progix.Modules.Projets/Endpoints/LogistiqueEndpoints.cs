using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <param name="Couts">Coût unitaire de l'ancien stock repris, par code d'article, dans l'unité du stock (DH la tonne pour le toron).</param>
public record RepriseStockInput(Dictionary<string, decimal>? Couts);

/// <summary>Logistique : suivi des commandes usine et état de stock par entité.</summary>
public static class LogistiqueEndpoints
{
    private static readonly (string Code, string Label)[] Etats = [(ACommander, "À commander"), .. CommandesEndpoints.Etats];

    public const string ACommander = "a_commander";

    /// <summary>
    /// Dalles dont la commande usine reste à créer : l'étape 4 est leur étape en cours et la commande n'est pas encore soumise à validation.
    /// Ce sont les dalles où la saisie de la commande est ouverte (projet ni supprimé ni bloqué).
    /// </summary>
    internal static IQueryable<Dalle> DallesACommander(ProjetsDbContext db, ClaimsPrincipal user) =>
        from d in db.Dalles.AsNoTracking()
        join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
        where !p.Supprime && !p.Bloque && d.EtapesFaites == Etapes.CommandeUsine - 1
            && !db.Etapes.Any(e => e.DalleId == d.Id && e.Numero == Etapes.CommandeUsine && e.FaitLe != null)
        select d;

    /// <summary>Dalles dont le coffrage attend sa réception (2026-12-25) : étape 3 en cours, sur un projet de post-tension de la société du compte, démarré, ni supprimé ni bloqué.</summary>
    internal static IQueryable<Dalle> DallesAReceptionner(ProjetsDbContext db, ClaimsPrincipal user) =>
        from d in db.Dalles.AsNoTracking()
        join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
        where !p.Supprime && !p.Bloque && p.Statut != StatutsProjet.Cree && p.Activite == Activites.PostTension && d.EtapesFaites == Etapes.ReceptionCoffrage - 1
        select d;

    /// <summary>La fonction réceptionne-t-elle les coffrages ? Le gestionnaire de stock, qui a le menu Logistique, n'est pas concerné.</summary>
    internal static bool Receptionne(ClaimsPrincipal user) => SuiviEndpoints.PeutRealiser(user, Etapes.Get(Etapes.ReceptionCoffrage));

    /// <summary>Réceptionner depuis la page Logistique : l'étape 3, et la modification de la logistique.</summary>
    internal static bool PeutReceptionner(ClaimsPrincipal user) => Receptionne(user) && user.Peut(Droits.Logistique, Droits.Modification);

    private static string Etat(CommandeUsine c, EtapeDalle e) => c.Etat(e.Validee);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/logistique").WithTags("Logistique").RequireAuthorization().Exige(Droits.Logistique);

        // Coffrages à réceptionner : les dalles dont les plans sont validés par le bureau de contrôle, les plus anciennes d'abord.
        g.MapGet("/receptions", async (ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!Receptionne(user)) return Results.Ok(new { voit = false, peutReceptionner = false, dalles = Array.Empty<object>() });
            var rows = await (
                from d in DallesAReceptionner(db, user)
                join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                select new { d, p, Depuis = db.Etapes.Where(e => e.DalleId == d.Id && e.Numero == Etapes.ValidationBct).Select(e => e.FaitLe).FirstOrDefault() }).ToListAsync();
            return Results.Ok(new
            {
                voit = true, peutReceptionner = PeutReceptionner(user),
                dalles = rows.OrderBy(r => r.Depuis ?? DateTime.MaxValue).ThenBy(r => r.p.Code).ThenBy(r => r.d.Numero).Select(r => new
                {
                    dalleId = r.d.Id, projetId = r.p.Id, reference = $"{r.p.Code}-{r.d.Suffixe}", emplacement = r.d.Emplacement,
                    projet = r.p.Libelle, projetCode = r.p.Code, ville = r.p.Ville, entite = r.p.Entite, surface = r.d.Surface, depuis = r.Depuis,
                }),
            });
        });

        // Réception du coffrage : c'est l'étape 3 du suivi, avec sa photo et ses préalables, sans quitter la page Logistique.
        g.MapPost("/receptions/{dalleId:guid}", async (Guid dalleId, RealisationInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours, INotificationsDirection notifications, ILoggerFactory logs) =>
        {
            if (!PeutReceptionner(user)) return Results.Forbid();
            // Une dalle de l'autre société, ou la zone d'une autre activité, répond comme une dalle inexistante.
            var projetId = await (from d in db.Dalles.AsNoTracking() join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                                  where d.Id == dalleId && p.Activite == Activites.PostTension select (Guid?)p.Id).FirstOrDefaultAsync();
            return projetId is not { } id ? Results.NotFound()
                : await SuiviEndpoints.RealiserAsync(id, dalleId, Etapes.ReceptionCoffrage, input, db, fichiers, user, contrats, encours, notifications, logs);
        });

        // Une commande apparaît ici dès qu'elle est soumise à validation ; avant, sa dalle figure dans « À commander » pour y créer la commande.
        g.MapGet("/commandes", async (ProjetsDbContext db, ClaimsPrincipal user, string? etat) =>
        {
            var rows = await (
                from c in db.CommandesUsine.AsNoTracking()
                join e in db.Etapes.AsNoTracking() on new { c.DalleId, Numero = Etapes.CommandeUsine } equals new { e.DalleId, e.Numero }
                join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                where e.FaitLe != null && !p.Supprime
                orderby c.Numero > 1 ? c.CreatedAt : e.FaitLe descending
                select new { c, e, d, p }).ToListAsync();
            var liste = rows.Select(r => new
            {
                commandeId = (Guid?)r.c.Id, numero = r.c.Numero, modifiee = r.c.Modifiee,
                dalleId = r.d.Id, projetId = r.p.Id, reference = $"{r.p.Code}-{r.d.Suffixe}", emplacement = r.d.Emplacement, projet = r.p.Libelle, entite = r.p.Entite, demandee = r.c.Numero > 1 ? (DateTime?)r.c.CreatedAt : r.e.FaitLe,
                contenu = string.Join(" · ", r.c.Lignes.GroupBy(l => l.Torons).OrderBy(x => x.Key)
                    .Select(x => $"S{x.Key} · {x.Sum(l => l.Nombre)} câbles · {x.Sum(l => l.Gaine):0.##} m")),
                validations = r.e.Validee ? "Deux validations"
                    : r.e.ValidationTechniqueLe == null && r.e.ValidationAdministrativeLe == null ? "Aucune validation"
                    : $"Technique : {(r.e.ValidationTechniqueLe != null ? "oui" : "non")} · administrative : {(r.e.ValidationAdministrativeLe != null ? "oui" : "non")}",
                etat = Etat(r.c, r.e),
            }).ToList();
            var aCommander = await (
                from d in DallesACommander(db, user)
                join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                orderby p.Code, d.Numero
                select new { d, p, c = db.CommandesUsine.FirstOrDefault(c => c.DalleId == d.Id) }).ToListAsync();
            liste.InsertRange(0, aCommander.Select(r => new
            {
                commandeId = (Guid?)null, numero = 1, modifiee = false,
                dalleId = r.d.Id, projetId = r.p.Id, reference = $"{r.p.Code}-{r.d.Suffixe}", emplacement = r.d.Emplacement, projet = r.p.Libelle, entite = r.p.Entite, demandee = (DateTime?)null,
                contenu = r.c is null || r.c.Lignes.Count == 0 ? "Commande à créer" : "Saisie commencée : " + string.Join(" · ", r.c.Lignes.GroupBy(l => l.Torons).OrderBy(x => x.Key)
                    .Select(x => $"S{x.Key} · {x.Sum(l => l.Nombre)} câbles · {x.Sum(l => l.Gaine):0.##} m")),
                validations = "", etat = ACommander,
            }));
            return Results.Ok(new
            {
                compteurs = Etats.Select(x => new { etat = x.Code, label = x.Label, nb = liste.Count(l => l.etat == x.Code) }),
                commandes = liste.Where(l => string.IsNullOrEmpty(etat) || l.etat == etat)
                    .Select(l => new { l.commandeId, l.numero, l.modifiee, l.dalleId, l.projetId, l.reference, l.emplacement, l.projet, l.entite, l.demandee, l.contenu, l.validations, l.etat, etatLabel = Etats.First(x => x.Code == l.etat).Label }),
            });
        });

        // Détail d'une commande usine (initiale ou complémentaire) : fiche isolée, consultable depuis la liste sans passer par le projet.
        g.MapGet("/commandes/{commandeId:guid}", async (Guid commandeId, ProjetsDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var row = await (
                from c in db.CommandesUsine.AsNoTracking()
                join e in db.Etapes.AsNoTracking() on new { c.DalleId, Numero = Etapes.CommandeUsine } equals new { e.DalleId, e.Numero }
                join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                where c.Id == commandeId && e.FaitLe != null
                select new { c, e, d, p }).FirstOrDefaultAsync();
            if (row is null) return Results.NotFound();
            var noms = await partenaires.NomsAsync([row.p.ClientId]);
            var etat = Etat(row.c, row.e);
            return Results.Ok(new
            {
                dalleId = row.d.Id, projetId = row.p.Id,
                reference = $"{row.p.Code}-{row.d.Suffixe}", emplacement = row.d.Emplacement, projet = row.p.Libelle, client = noms.GetValueOrDefault(row.p.ClientId, ""),
                entite = row.p.Entite, entiteLabel = Entites.Labels.GetValueOrDefault(row.p.Entite, row.p.Entite),
                adresse = row.p.Adresse, ville = row.p.Ville,
                bloc = row.d.Bloc, immeuble = row.d.Immeuble, niveau = Dalle.NiveauLabel(row.d.Niveau), surface = row.d.Surface, detailDalle = row.d.Detail,
                demandee = row.e.FaitLe, demandeePar = row.e.FaitPar,
                validationTechniquePar = row.e.ValidationTechniquePar, validationTechniqueLe = row.e.ValidationTechniqueLe,
                validationAdministrativePar = row.e.ValidationAdministrativePar, validationAdministrativeLe = row.e.ValidationAdministrativeLe,
                fabricationLe = row.c.FabricationLe, livreeLe = row.c.LivreeLe, recueLe = row.c.RecueLe, suiviPar = row.c.SuiviPar,
                etat, etatLabel = Etats.First(x => x.Code == etat).Label,
                commandeId = row.c.Id, numero = row.c.Numero,
                surfaceCommande = row.c.Surface,
                tendons = row.c.Lignes.Select(l => new
                {
                    numero = l.Numero, torons = l.Torons, sens = l.Sens, longueur = l.Longueur, ancrages = l.Ancrages,
                    modifiee = l.ModifieLe != null && !l.Ajoutee, ajoutee = l.Ajoutee, avant = l.Avant, modifieLe = l.ModifieLe,
                }),
                accessoires = row.c.Accessoires.Select(a => new { libelle = a.Libelle, unite = a.Unite, quantite = a.Quantite }),
                modifications = row.c.Modifications.OrderByDescending(m => m.Le).Select(m => new { le = m.Le, par = m.Par, etat = CommandesEndpoints.LabelEtat(m.Etat), changements = m.Changements }),
                annuleeLe = row.c.AnnuleeLe, annuleePar = row.c.AnnuleePar, motifAnnulation = row.c.MotifAnnulation,
                peutPreparer = CommandesEndpoints.PeutPreparer(user), peutRecevoir = CommandesEndpoints.PeutRecevoir(user), peutAnnuler = CommandesEndpoints.PeutAnnuler(user),
            });
        });

        // État de la commande : préparée, envoyée au chantier, reçue au chantier, annulée (avec motif). Chaque action a ses rôles.
        g.MapPost("/commandes/{commandeId:guid}/etat", async (Guid commandeId, ChangementEtatInput input, ProjetsDbContext db, IStockPostTension stock, ClaimsPrincipal user) =>
        {
            var c = await db.CommandesUsine.FirstOrDefaultAsync(x => x.Id == commandeId);
            var e = c is null ? null : await db.Etapes.AsNoTracking().FirstOrDefaultAsync(x => x.DalleId == c.DalleId && x.Numero == Etapes.CommandeUsine);
            if (c is null || e is null) return Results.NotFound();
            return await CommandesEndpoints.ChangerEtat(db, stock, c, e.Validee, input, user);
        });

        // Synthèse annuelle : matière livrée par mois et par entité. Le tonnage de torons se calcule à 1,18 kg par mètre (toron T15,7).
        g.MapGet("/synthese", async (int? annee, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var an = annee ?? HeureMaroc.Maintenant.Year;
            var debut = new DateTime(an, 1, 1, 0, 0, 0, DateTimeKind.Utc); var fin = debut.AddYears(1);
            var rows = await (
                from c in db.CommandesUsine.AsNoTracking()
                join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                where c.LivreeLe >= debut && c.LivreeLe < fin && c.AnnuleeLe == null
                select new { c, p.Entite, d.Surface }).ToListAsync();
            const decimal KgParMetre = 1.18m;
            object Ligne(string libelle, IEnumerable<dynamic> x)
            {
                var l = x.ToList();
                var metres = l.Sum(r => (decimal)((CommandeUsine)r.c).Lignes.Sum(v => v.MetresTorons));
                return new
                {
                    libelle, commandes = l.Count, surface = l.Sum(r => (decimal)r.Surface), ancrages = l.Sum(r => ((CommandeUsine)r.c).Lignes.Sum(v => v.Ancrages)),
                    gaine = l.Sum(r => (decimal)((CommandeUsine)r.c).Lignes.Sum(v => v.Gaine)), torons = metres, tonnes = Math.Round(metres * KgParMetre / 1000m, 3),
                };
            }
            var noms = System.Globalization.CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.MonthNames;
            return Results.Ok(new
            {
                annee = an, kgParMetre = KgParMetre,
                total = Ligne("Année", rows),
                entites = Entites.Labels.Where(e => user.VoitEntite(e.Key)).Select(e => Ligne(e.Key, rows.Where(r => r.Entite == e.Key))),
                mois = Enumerable.Range(1, 12).Select(m => Ligne(noms[m - 1], rows.Where(r => r.c.LivreeLe!.Value.Month == m))),
            });
        });

        // Stock unique (décidé le 2026-12-12) : la logistique lit le stock de post-tension tenu par le négoce. Les mouvements se saisissent
        // et les seuils se règlent dans le négoce (page Stock, fiche article) ; la logistique n'a plus de stock propre.
        // Les champs « article », « restant », « seuil » et « bas » restent ceux que lisent les tableaux de bord.
        g.MapGet("/stock", async (string entite, DateOnly? du, DateOnly? au, IStockPostTension stock) =>
        {
            if (!Entites.Labels.ContainsKey(entite)) return Results.NotFound();
            var e = await stock.EtatAsync(entite, du, au);
            return Results.Ok(new
            {
                entite,
                articles = e.Articles.Select(a => new { code = a.Code, article = a.Article, unite = a.Unite, restant = a.Stock, metres = a.Metres, seuil = a.Seuil, bas = a.SousSeuil }),
                mouvements = e.Mouvements.Select(m => new { date = m.Le, jour = m.Date, article = m.Article, type = m.Type, quantite = m.Quantite, unite = m.Unite, piece = m.Piece, motif = m.Motif, par = m.Par }),
            });
        });

        // Reprise de l'ancien stock de la logistique (décidée le 2026-12-12) : aperçu par entité, puis reprise unique au coût saisi par article.
        // Réservée à qui fixe les prix d'achat, puisqu'elle donne sa valeur au stock repris.
        g.MapGet("/reprise-stock", async (ProjetsDbContext db, IStockPostTension stock, ClaimsPrincipal user) =>
        {
            var faite = await stock.RepriseFaiteAsync();
            var entites = new List<object>();
            foreach (var entite in Entites.Labels.Keys.Where(user.VoitEntite))
            {
                var lignes = await RepriseStock.AncienStockAsync(db, entite);
                entites.Add(new
                {
                    entite, libelle = Entites.Labels[entite],
                    lignes = lignes.Select(l => new { code = l.Code, article = l.Article, unite = l.Unite, initial = l.Initial, mouvements = l.Mouvements, consomme = l.Consomme, restant = l.Restant, seuil = l.Seuil, supprime = l.Supprime }),
                });
            }
            var commandes = await RepriseStock.CommandesEnvoyeesAsync(db);
            return Results.Ok(new { faite, aReprendre = !faite && (commandes.Count > 0 || (await RepriseStock.LignesAsync(db)).Any(l => l.Restant > 0)), commandesEnvoyees = commandes.Count, entites });
        }).Exige(Droits.NegocePrixAchat, Droits.Modification);

        g.MapPost("/reprise-stock", async (RepriseStockInput input, ProjetsDbContext db, IStockPostTension stock, ClaimsPrincipal user) =>
        {
            // La reprise porte sur l'ancien stock des deux sociétés en une seule fois (tout ou rien) : refusée à un compte limité à une société.
            if (user.EntiteImposee() is { } compte) return RefusEntite.Refuser(RefusEntite.MessageDeuxSocietes("La reprise de l'ancien stock", compte));
            var refus = await stock.ReprendreAsync(await RepriseStock.LignesAsync(db), await RepriseStock.CommandesEnvoyeesAsync(db),
                input.Couts ?? new Dictionary<string, decimal>(), user.UserName());
            return refus is null ? Results.NoContent() : ProjetsEndpoints.Conflit(refus);
        }).Exige(Droits.NegocePrixAchat, Droits.Modification);
    }
}
