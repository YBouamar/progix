using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Projets.Application;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <param name="Version">Version lue par l'écran : une saisie faite sur une version dépassée est refusée. Absente à la création.</param>
public record DemandeInput(string? Libelle, string? Description, string? Ville, string? Client, Guid? CommercialId, string? Entite, DateOnly? DateEntree, string? Remarque, int? Version);

/// <param name="IngenieurIds">Tous les ingénieurs de la demande, dans l'ordre : le premier est proposé comme ingénieur du devis.</param>
public record AffectationDemandeInput(List<Guid>? IngenieurIds, DateOnly? DateLimite, int? Version);

public record DateLimiteInput(DateOnly? Date, int? Version);

/// <summary>Planning des demandes (décidé le 2026-12-23) : une demande s'enregistre avec son seul libellé, s'affecte, se travaille, puis s'envoie.</summary>
public static class PlanningEndpoints
{
    private const int AgendaMax = 1000;
    private const string VersionDepassee = "Cette demande vient d'être modifiée par une autre personne : fermez-la et rouvrez-la avant d'enregistrer.";

    private const string LigneDepassee = "Cette demande vient d'être modifiée par une autre personne. Vérifiez la ligne, puis recommencez.";
    private const string AffectationReservee = "Votre fonction ne permet pas d'affecter les ingénieurs ni de fixer la date limite.";

    private static IResult Interdit(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/planning").WithTags("Planning").RequireAuthorization();

        g.MapGet("/referentiel", async (AccesPlanning acces, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var actifs = (await users.ParQualiteAsync(Droits.QualiteIngenieur)).DistinctBy(u => u.Id).ToList();
            // Un ingénieur désactivé garde ses demandes : il sert encore au filtre, sans être proposé à l'affectation.
            var affectes = await acces.Visibles(user).AsNoTracking().SelectMany(d => d.Ingenieurs).Select(i => new { i.UserId, i.UserNom }).Distinct().ToListAsync();
            var anciens = affectes.Where(a => actifs.All(u => u.Id != a.UserId)).DistinctBy(a => a.UserId);
            return Results.Ok(new
            {
                ingenieurs = actifs.Select(u => new { id = u.Id, nom = u.Nom, actif = true }).Concat(anciens.Select(a => new { id = a.UserId, nom = a.UserNom, actif = false })),
                commerciaux = (await users.ParQualiteAsync(Droits.QualiteCommercial)).Select(u => new { id = u.Id, nom = u.Nom }),
                entites = Entites.Labels.Where(e => user.VoitEntite(e.Key)).Select(e => new { code = e.Key, label = e.Value }),
                etats = EtatsDemande.Labels.Select(e => new { code = e.Key, label = e.Value }),
            });
        });

        // Liste groupée par date limite, celles sans date d'abord, filtrée par limiteDu, limiteAu ou quand (retard, aujourdhui, semaine, sans_date).
        // Avec « du » et « au », les demandes de la période (agenda) et à part celles qui n'ont pas de date.
        g.MapGet("/", async (ProjetsDbContext db, AccesPlanning acces, IFichiersLookup fichiers, IDemandesDevisLookup demandesDevis, ClaimsPrincipal user, string? etat, string? alerte, Guid? ingenieur, string? entite, string? q,
            string? quand, DateOnly? limiteDu, DateOnly? limiteAu, DateOnly? du, DateOnly? au, int page = 1, int pageSize = 50) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var jour = HeureMaroc.Aujourdhui;
            var demain = jour.AddDays(1);
            var query = acces.Visibles(user).AsNoTracking();
            if (ingenieur is Guid ing) query = query.Where(d => d.Ingenieurs.Any(i => i.UserId == ing));
            // Compte limité à une société : le contrôle des droits impose « entite » à la requête, ce qui cacherait ses demandes sans société.
            if (user.EntiteImposee() is null && FiltresListe.Valeurs(entite) is { Length: > 0 } ents) query = query.Where(d => ents.Contains(d.Entite!));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(d => EF.Functions.ILike(d.Libelle, like) || EF.Functions.ILike(d.Client ?? "", like) || EF.Functions.ILike(d.Ville ?? "", like)
                    || EF.Functions.ILike(d.CommercialNom ?? "", like) || EF.Functions.ILike(d.Description ?? "", like) || EF.Functions.ILike(d.Remarque ?? "", like) || EF.Functions.ILike(d.DemandeDevisCode ?? "", like)
                    || db.Projets.Any(p => p.Id == d.ProjetId && EF.Functions.ILike(p.Code, like)));
            }
            // Compteurs calculés avant les filtres d'état et d'alerte, qu'ils servent à choisir.
            var ouvertes = query.Where(d => EtatsDemande.Ouvertes.Contains(d.Etat));
            var retards = ouvertes.Where(d => d.DateLimite < jour);
            var proches = ouvertes.Where(d => d.DateLimite >= jour && d.DateLimite <= demain);
            var compteurs = new { retard = await retards.CountAsync(), proche = await proches.CountAsync(), aAffecter = await query.CountAsync(d => d.Etat == EtatsDemande.AAffecter) };

            query = alerte switch { AlerteDemande.Retard => retards, AlerteDemande.Proche => proches, _ => query };
            if (etat == "ouvertes") query = query.Where(d => EtatsDemande.Ouvertes.Contains(d.Etat));
            else if (!string.IsNullOrWhiteSpace(etat)) query = query.Where(d => d.Etat == etat);

            // Dans un jour : les demandes ouvertes d'abord, puis les envoyées et annulées, les plus récentes en tête.
            IOrderedQueryable<DemandePlanning> Trier(IQueryable<DemandePlanning> x) => x.OrderBy(d => d.DateLimite != null).ThenBy(d => d.DateLimite)
                .ThenBy(d => EtatsDemande.Ouvertes.Contains(d.Etat) ? 0 : 1).ThenByDescending(d => d.DateEntree).ThenByDescending(d => d.CreatedAt).ThenBy(d => d.Id);
            async Task<List<object>> Lire(IQueryable<DemandePlanning> x) => await LignesAsync(await x.Include(d => d.Ingenieurs).ToListAsync(), db, fichiers, demandesDevis, user);

            if (du is DateOnly debut && au is DateOnly fin)
                return Results.Ok(new
                {
                    items = await Lire(query.Where(d => d.DateLimite >= debut && d.DateLimite <= fin).OrderBy(d => d.DateLimite).ThenBy(d => d.CreatedAt).Take(AgendaMax)),
                    sansDate = await Lire(Trier(query.Where(d => d.DateLimite == null && EtatsDemande.Ouvertes.Contains(d.Etat))).Take(AgendaMax)),
                    compteurs, aujourdhui = jour,
                });

            var lundi = jour.AddDays(-(((int)jour.DayOfWeek + 6) % 7));
            var dimanche = lundi.AddDays(6);
            query = quand switch
            {
                AlerteDemande.Retard => query.Where(d => EtatsDemande.Ouvertes.Contains(d.Etat) && d.DateLimite < jour),
                "aujourdhui" => query.Where(d => d.DateLimite == jour),
                "semaine" => query.Where(d => d.DateLimite >= lundi && d.DateLimite <= dimanche),
                "sans_date" => query.Where(d => d.DateLimite == null),
                _ => query,
            };
            if (limiteDu is DateOnly d1) query = query.Where(d => d.DateLimite >= d1);
            if (limiteAu is DateOnly d2) query = query.Where(d => d.DateLimite <= d2);
            var ligne = await Trier(query).Skip((page - 1) * pageSize).Take(pageSize).Select(d => d.DateLimite).ToListAsync();
            // Jours montrés sur la page, avec leur vrai total : un groupe coupé par la page le garde.
            var (dates, sans) = (ligne.OfType<DateOnly>().Distinct().ToList(), ligne.Contains(null));
            var groupes = (await query.Where(d => d.DateLimite == null ? sans : dates.Contains(d.DateLimite.Value)).GroupBy(d => d.DateLimite)
                .Select(x => new { date = x.Key, nb = x.Count(), ouvertes = x.Count(d => EtatsDemande.Ouvertes.Contains(d.Etat)) }).ToListAsync()).OrderBy(x => x.date is not null).ThenBy(x => x.date);
            return Results.Ok(new { items = await Lire(Trier(query).Skip((page - 1) * pageSize).Take(pageSize)), groupes, total = await query.CountAsync(), page, pageSize, compteurs, aujourdhui = jour });
        });

        g.MapPost("/", async (DemandeInput input, ProjetsDbContext db, IUtilisateursLookup users, IDemandesDevisLookup demandesDevis, ClaimsPrincipal user) =>
        {
            if (user.RefusPiece(Texte(input.Entite)) is { } interdit) return interdit;
            var d = new DemandePlanning { CreeParId = user.UserId(), CreePar = user.UserName(), DateEntree = HeureMaroc.Aujourdhui };
            var erreurs = await AppliquerAsync(d, input, users, user.EntiteImposee());
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            db.DemandesPlanning.Add(d);
            await db.SaveChangesAsync();
            return Results.Created($"/api/planning/{d.Id}", await DetailAsync(d, db, demandesDevis, user));
        });

        g.MapGet("/{id:guid}", async (Guid id, ProjetsDbContext db, AccesPlanning acces, IFichiersContenu contenu, IDemandesDevisLookup demandesDevis, ClaimsPrincipal user) =>
        {
            var d = await acces.Visibles(user).AsNoTracking().Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            // Déplacement des fichiers interrompu pendant la transformation : il se termine ici.
            if (d.ProjetId is Guid pid) await contenu.DeplacerAsync(DemandePlanning.Contexte, d.Id, FichiersProjet.Nom, pid);
            return Results.Ok(await DetailAsync(d, db, demandesDevis, user));
        });

        g.MapPut("/{id:guid}", (Guid id, DemandeInput input, Contexte c, IUtilisateursLookup users) => c.AgirAsync(id, async d =>
        {
            if (input.Version is int v && v != d.Version) return ProjetsEndpoints.Conflit(VersionDepassee);
            if (d.RefusSaisir() is { } refus) return ProjetsEndpoints.Conflit(refus);
            if (c.User.RefusPiece(Texte(input.Entite)) is { } interdit) return interdit;
            var erreurs = await AppliquerAsync(d, input, users, c.User.EntiteImposee() is null ? null : d.Entite);
            return erreurs.Count > 0 ? Results.ValidationProblem(erreurs) : null;
        }));

        // Ingénieurs et date limite : qui a le droit d'affecter, tant que la demande n'est ni envoyée ni annulée.
        g.MapPut("/{id:guid}/affectation", (Guid id, AffectationDemandeInput input, Contexte c, ProjetsDbContext db, IUtilisateursLookup users) => c.AgirAsync(id, async d =>
        {
            if (!AccesPlanning.Affecte(c.User)) return Interdit(AffectationReservee);
            if (input.Version is int v && v != d.Version) return ProjetsEndpoints.Conflit(VersionDepassee);
            if (d.RefusAffecter() is { } refus) return ProjetsEndpoints.Conflit(refus);
            var voulus = (input.IngenieurIds ?? []).Distinct().ToList();
            if (voulus.Count == 0 && d.Etat == EtatsDemande.EnCours) return ProjetsEndpoints.Conflit("Une demande en cours garde au moins un ingénieur.");
            var nouveaux = voulus.Where(x => d.Ingenieurs.All(i => i.UserId != x)).ToList();
            var proposes = nouveaux.Count == 0 ? [] : await users.ParQualiteAsync(Droits.QualiteIngenieur);
            if (nouveaux.Any(x => proposes.All(u => u.Id != x))) return ProjetsEndpoints.Conflit("Ingénieur introuvable ou inactif.");
            db.IngenieursDemandes.RemoveRange(d.Ingenieurs.Where(i => !voulus.Contains(i.UserId)).ToList());
            db.IngenieursDemandes.AddRange(nouveaux.Select(x => new IngenieurDemande { DemandeId = d.Id, UserId = x, UserNom = proposes.First(u => u.Id == x).Nom, AffectePar = c.User.UserName() }));
            d.Ingenieurs.RemoveAll(i => !voulus.Contains(i.UserId));
            foreach (var i in d.Ingenieurs) i.Ordre = voulus.IndexOf(i.UserId);
            d.FixerLimite(input.DateLimite);
            d.SuivreAffectation();
            return null;
        }));

        // Date limite seule, changée sur la ligne de la liste ; vide, elle est retirée.
        g.MapPut("/{id:guid}/date-limite", (Guid id, DateLimiteInput input, Contexte c) => c.AgirAsync(id, d =>
        {
            if (!AccesPlanning.Affecte(c.User)) return Task.FromResult<IResult?>(Interdit(AffectationReservee));
            if (input.Version is int v && v != d.Version) return Task.FromResult<IResult?>(ProjetsEndpoints.Conflit(LigneDepassee));
            if (d.RefusAffecter() is { } refus) return Task.FromResult<IResult?>(ProjetsEndpoints.Conflit(refus));
            d.FixerLimite(input.Date);
            return Task.FromResult<IResult?>(null);
        }));

        Geste("commencer", AccesPlanning.Travaille, "Seuls un ingénieur affecté et le chef de projet commencent une demande.", d => d.RefusCommencer(), (d, par) => d.Commencer(par));
        Geste("envoyer", AccesPlanning.Travaille, "Seuls un ingénieur affecté et le chef de projet marquent une demande envoyée.", d => d.RefusEnvoyer(), (d, par) => d.Envoyer(par));
        Geste("annuler-envoi", (u, _) => AccesPlanning.Dirige(u), "Votre fonction ne permet pas d'annuler un envoi.", d => d.RefusAnnulerEnvoi(), (d, _) => d.AnnulerEnvoi());
        Geste("retablir", (u, _) => AccesPlanning.Dirige(u), "Votre fonction ne permet pas de rétablir une demande.", d => d.RefusRetablir(), (d, _) => d.Retablir());

        g.MapPost("/{id:guid}/annuler", (Guid id, MotifInput input, Contexte c) => c.AgirAsync(id, d =>
        {
            if (!AccesPlanning.Dirige(c.User)) return Task.FromResult<IResult?>(Interdit("Votre fonction ne permet pas d'annuler une demande."));
            if (d.RefusAnnuler() is { } refus) return Task.FromResult<IResult?>(ProjetsEndpoints.Conflit(refus));
            var motif = input.Motif?.Trim() ?? "";
            if (motif.Length == 0) return Task.FromResult<IResult?>(ProjetsEndpoints.MotifRequis());
            if (motif.Length > DemandePlanning.MotifMax) return Task.FromResult<IResult?>(ProjetsEndpoints.Conflit($"Le motif compte au plus {DemandePlanning.MotifMax} caractères."));
            d.Annuler(motif, c.User.UserName());
            return Task.FromResult<IResult?>(null);
        }));

        // Transformation en projet : une seule fois, le projet et son lien dans la même transaction ; les fichiers suivent.
        g.MapPost("/{id:guid}/projet", async (Guid id, ProjetInput input, Contexte c, IPartenairesLookup partenaires, IUtilisateursLookup users, IFichiersContenu contenu, ILoggerFactory logs) =>
        {
            Projet? projet = null;
            var r = await c.AgirAsync(id, async d =>
            {
                if (!AccesPlanning.Travaille(c.User, d)) return Interdit("Seuls un ingénieur affecté et le chef de projet transforment une demande en projet.");
                if (!c.User.Peut(Droits.ProjetsFiche, Droits.Modification)) return Interdit("Votre fonction ne permet pas de créer un projet.");
                if (d.RefusTransformer() is { } refus) return ProjetsEndpoints.Conflit(refus);
                (projet, var refusProjet) = await ProjetsEndpoints.CreerAsync(input, c.Db, partenaires, users, c.User);
                if (projet is null) return refusProjet;
                d.ProjetId = projet.Id;
                // La demande garde la société pour laquelle elle a été faite ; sans société, elle prend celle de son projet.
                d.Entite ??= projet.Entite;
                d.TransformeeLe = DateTime.UtcNow;
                d.TransformeePar = c.User.UserName();
                return null;
            });
            if (projet is null) return r;
            // Le projet est créé quoi qu'il arrive : un déplacement manqué se reprend à la prochaine lecture.
            try { await contenu.DeplacerAsync(DemandePlanning.Contexte, id, FichiersProjet.Nom, projet.Id); }
            catch (Exception ex) { logs.CreateLogger("Planning").LogWarning(ex, "Fichiers de la demande {Demande} non déplacés vers le projet {Projet}", id, projet.Id); }
            return Results.Created($"/api/projets/{projet.Id}", await ProjetsEndpoints.ToDetail(projet, partenaires));
        });

        // Fiche du projet : la demande dont il vient, avec ses ingénieurs. Le lien ne s'ouvre qu'à qui voit la demande.
        app.MapGet("/api/projets/{id:guid}/demande", async (Guid id, ProjetsDbContext db, AccesPlanning acces, ClaimsPrincipal user) =>
        {
            var d = await db.DemandesPlanning.AsNoTracking().Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.ProjetId == id);
            return Results.Ok(new
            {
                demande = d is null ? null : new
                {
                    id = d.Id, ingenieurs = d.Ingenieurs.OrderBy(i => i.Ordre).Select(i => new { id = i.UserId, nom = i.UserNom }), dateLimite = d.DateLimite,
                    etatLabel = EtatsDemande.Labels[d.Etat], alerte = AlerteDemande.Pour(d.DateLimite, d.Etat, HeureMaroc.Aujourdhui), visible = await acces.VoitAsync(user, d.Id),
                },
            });
        }).WithTags("Planning").RequireAuthorization();

        void Geste(string chemin, Func<ClaimsPrincipal, DemandePlanning, bool> droit, string interdit, Func<DemandePlanning, string?> refuser, Action<DemandePlanning, string> appliquer) =>
            g.MapPost($"/{{id:guid}}/{chemin}", (Guid id, Contexte c) => c.AgirAsync(id, d =>
            {
                if (!droit(c.User, d)) return Task.FromResult<IResult?>(Interdit(interdit));
                if (refuser(d) is { } refus) return Task.FromResult<IResult?>(ProjetsEndpoints.Conflit(refus));
                appliquer(d, c.User.UserName());
                return Task.FromResult<IResult?>(null);
            }));
    }

    /// <summary>Ce qu'il faut pour agir sur une demande : elle est verrouillée, relue si la personne la voit, puis rendue à jour.</summary>
    internal sealed record Contexte(ProjetsDbContext Db, AccesPlanning Acces, IDemandesDevisLookup DemandesDevis, ClaimsPrincipal User)
    {
        /// <summary>Liaison des paramètres des routes : tout vient des services et de la requête.</summary>
        public static ValueTask<Contexte?> BindAsync(HttpContext http)
        {
            T S<T>() where T : notnull => (T)http.RequestServices.GetService(typeof(T))!;
            return ValueTask.FromResult<Contexte?>(new(S<ProjetsDbContext>(), S<AccesPlanning>(), S<IDemandesDevisLookup>(), http.User));
        }

        /// <param name="appliquer">Modifie la demande, ou renvoie la réponse du refus.</param>
        public async Task<IResult> AgirAsync(Guid id, Func<DemandePlanning, Task<IResult?>> appliquer)
        {
            await using var tx = await Db.Database.BeginTransactionAsync();
            await Db.VerrouillerDemandeAsync(id);
            var d = await Acces.Visibles(User).Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (await appliquer(d) is { } refus) return refus;
            d.Version++;
            d.UpdatedAt = DateTime.UtcNow;
            await Db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(await DetailAsync(d, Db, DemandesDevis, User));
        }
    }

    private static string? Texte(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <param name="entiteParDefaut">Société retenue si aucune n'est saisie : pour un compte limité, la sienne à la création, celle de la demande ensuite.</param>
    private static async Task<Dictionary<string, string[]>> AppliquerAsync(DemandePlanning d, DemandeInput i, IUtilisateursLookup users, string? entiteParDefaut)
    {
        var e = new Dictionary<string, string[]>();
        var libelle = i.Libelle?.Trim() ?? "";
        if (libelle.Length == 0) e["libelle"] = ["Le libellé est obligatoire."];
        void Longueur(string cle, string? valeur, int max) { if (valeur?.Trim().Length > max) e[cle] = [$"Au plus {max} caractères."]; }
        Longueur("libelle", libelle, DemandePlanning.LibelleMax);
        Longueur("description", i.Description, DemandePlanning.TexteMax);
        Longueur("remarque", i.Remarque, DemandePlanning.TexteMax);
        Longueur("ville", i.Ville, 100);
        Longueur("client", i.Client, 200);
        var entite = Texte(i.Entite) ?? entiteParDefaut;
        if (entite is not null && !Entites.Labels.ContainsKey(entite)) e["entite"] = ["Société inconnue."];
        var commercial = await ProjetsEndpoints.CommercialAsync(i.CommercialId, users, e, d.CommercialId, d.CommercialNom);
        if (e.Count > 0) return e;
        d.Libelle = libelle;
        d.Description = Texte(i.Description);
        d.Ville = Texte(i.Ville);
        d.Client = Texte(i.Client);
        d.CommercialId = commercial?.Id;
        d.CommercialNom = commercial?.Nom;
        d.Entite = entite;
        d.DateEntree = i.DateEntree ?? d.DateEntree;
        d.Remarque = Texte(i.Remarque);
        return e;
    }

    private static async Task<List<object>> LignesAsync(IReadOnlyCollection<DemandePlanning> demandes, ProjetsDbContext db, IFichiersLookup fichiers, IDemandesDevisLookup demandesDevis, ClaimsPrincipal user)
    {
        var projetIds = demandes.Select(d => d.ProjetId).OfType<Guid>().ToList();
        var projets = await db.Projets.AsNoTracking().Where(p => projetIds.Contains(p.Id)).Select(p => new ProjetLie(p.Id, p.Code, p.Libelle, p.Supprime, p.Entite)).ToDictionaryAsync(p => p.Id);
        // Devenue un projet, la demande montre les documents du projet.
        var siens = await fichiers.NombresAsync(DemandePlanning.Contexte, demandes.Where(d => d.ProjetId is null && d.DemandeDevisId is null).Select(d => d.Id).ToList());
        var sources = await SourcesAsync(demandes, demandesDevis);
        var plans = await fichiers.NombresAsync(IPlanningDemandesDevis.ContexteFichiers, demandes.Where(d => d.ProjetId is null).Select(d => d.DemandeDevisId).OfType<Guid>().ToList());
        var duProjet = await fichiers.NombresAsync(FichiersProjet.Nom, projetIds);
        var jour = HeureMaroc.Aujourdhui;
        var ecrit = AccesPlanning.Ecrit(user);
        var affecte = ecrit && AccesPlanning.Affecte(user);
        return demandes.Select(d => Ligne(d, d.DemandeDevisId is Guid ddv ? sources.GetValueOrDefault(ddv) : null)).ToList();

        object Ligne(DemandePlanning d, DemandeDevisPlanning? s) => new
        {
            // Gestes proposés sur la ligne : modifier la fiche, changer la date limite. Une demande de devis se tient sur son écran.
            modifier = ecrit && d.RefusSaisir() is null, affecter = affecte && d.RefusAffecter() is null, version = d.Version,
            id = d.Id, libelle = s?.Libelle ?? d.Libelle, client = s?.Client ?? d.Client, ville = s is null ? d.Ville : s.Ville, commercial = s?.CommercialNom ?? d.CommercialNom, entite = d.Entite, dateEntree = d.DateEntree, dateLimite = d.DateLimite,
            etat = d.Etat, etatLabel = EtatsDemande.Labels[d.Etat], alerte = AlerteDemande.Pour(d.DateLimite, d.Etat, jour), envoyeeLe = d.EnvoyeeLe, remarque = d.Remarque,
            ingenieurs = d.Ingenieurs.OrderBy(i => i.Ordre).Select(i => new { id = i.UserId, nom = i.UserNom }),
            fichiers = d.ProjetId is Guid p ? Cache(user, projets.GetValueOrDefault(p)) ? 0 : duProjet.GetValueOrDefault(p) : d.DemandeDevisId is Guid ddv ? plans.GetValueOrDefault(ddv) : siens.GetValueOrDefault(d.Id),
            demandeDevis = d.DemandeDevisId is null ? null : new { id = d.DemandeDevisId, code = d.DemandeDevisCode, enAttente = d.AttendDecision, visible = s is not null && OuvreDemandeDevis(user, s) },
            projet = d.ProjetId is Guid pid && !Cache(user, projets.GetValueOrDefault(pid)) ? projets.GetValueOrDefault(pid) : null,
        };
    }

    /// <summary>Informations actuelles des demandes de devis : elles se tiennent sur leur écran, le planning les relit.</summary>
    private static async Task<IReadOnlyDictionary<Guid, DemandeDevisPlanning>> SourcesAsync(IEnumerable<DemandePlanning> demandes, IDemandesDevisLookup demandesDevis)
    {
        var ids = demandes.Select(d => d.DemandeDevisId).OfType<Guid>().ToList();
        return ids.Count == 0 ? new Dictionary<Guid, DemandeDevisPlanning>() : await demandesDevis.DemandesAsync(ids);
    }

    /// <summary>L'écran d'une demande de devis s'ouvre à qui les suit ou les décide, dans sa société.</summary>
    private static bool OuvreDemandeDevis(ClaimsPrincipal user, DemandeDevisPlanning s) => user.VoitEntite(s.Entite) && (user.Peut(Droits.ComDemandesDevis) || user.Peut(Droits.DemandesDevisDecision));

    /// <summary>Projet passé à l'autre société : un compte limité garde sa demande, mais ne voit rien du projet.</summary>
    private static bool Cache(ClaimsPrincipal user, ProjetLie? p) => p is not null && !user.VoitEntite(p.Entite);

    internal sealed record ProjetLie(Guid Id, string Code, string Libelle, bool Supprime, string Entite);

    internal static async Task<object> DetailAsync(DemandePlanning d, ProjetsDbContext db, IDemandesDevisLookup demandesDevis, ClaimsPrincipal user)
    {
        var source = d.DemandeDevisId is Guid ddv ? (await SourcesAsync([d], demandesDevis)).GetValueOrDefault(ddv) : null;
        var ouvreDemandeDevis = source is not null && OuvreDemandeDevis(user, source);
        var projet = d.ProjetId is Guid pid ? await db.Projets.AsNoTracking().Where(p => p.Id == pid).Select(p => new ProjetLie(p.Id, p.Code, p.Libelle, p.Supprime, p.Entite)).FirstOrDefaultAsync() : null;
        var ecrit = AccesPlanning.Ecrit(user);
        var dirige = ecrit && AccesPlanning.Dirige(user);
        var travaille = ecrit && AccesPlanning.Travaille(user, d);
        return new
        {
            id = d.Id, version = d.Version, libelle = source?.Libelle ?? d.Libelle, description = source is null ? d.Description : source.Note, ville = source is null ? d.Ville : source.Ville,
            client = source?.Client ?? d.Client, commercialId = source?.CommercialId ?? d.CommercialId, commercial = source?.CommercialNom ?? d.CommercialNom,
            demandeDevis = d.DemandeDevisId is null ? null : new { id = d.DemandeDevisId, code = d.DemandeDevisCode, enAttente = d.AttendDecision, visible = ouvreDemandeDevis, contexteFichiers = IPlanningDemandesDevis.ContexteFichiers },
            entite = d.Entite, entiteLabel = d.Entite is null ? null : Entites.Labels.GetValueOrDefault(d.Entite, d.Entite), dateEntree = d.DateEntree, remarque = d.Remarque,
            dateLimite = d.DateLimite, alerte = AlerteDemande.Pour(d.DateLimite, d.Etat, HeureMaroc.Aujourdhui), etat = d.Etat, etatLabel = EtatsDemande.Labels[d.Etat],
            ingenieurs = d.Ingenieurs.OrderBy(i => i.Ordre).Select(i => new { id = i.UserId, nom = i.UserNom, affecteLe = i.AffecteLe, affectePar = i.AffectePar }),
            creePar = d.CreePar, creeLe = d.CreatedAt, commenceLe = d.CommenceLe, commencePar = d.CommencePar,
            envoyeeLe = d.EnvoyeeLe, envoyeePar = d.EnvoyeePar, envoyeeParDevis = d.EnvoyeeParDevis,
            annuleeLe = d.AnnuleeLe, annuleePar = d.AnnuleePar, annulationMotif = d.AnnulationMotif, projet = Cache(user, projet) ? null : projet, projetCache = Cache(user, projet), transformeeLe = d.TransformeeLe, transformeePar = d.TransformeePar,
            // Gestes proposés à l'écran ; l'API les contrôle de toute façon.
            gestes = new
            {
                modifier = ecrit && d.RefusSaisir() is null, decider = d.AttendDecision && ouvreDemandeDevis && user.Peut(Droits.DemandesDevisDecision), affecter = ecrit && AccesPlanning.Affecte(user) && d.RefusAffecter() is null,
                commencer = travaille && d.RefusCommencer() is null, envoyer = travaille && d.RefusEnvoyer() is null, annulerEnvoi = dirige && d.RefusAnnulerEnvoi() is null,
                annuler = dirige && d.RefusAnnuler() is null, retablir = dirige && d.RefusRetablir() is null,
                transformer = travaille && d.RefusTransformer() is null && user.Peut(Droits.ProjetsFiche, Droits.Modification),
            },
        };
    }
}
