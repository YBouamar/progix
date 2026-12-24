using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Progix.Modules.Taches.Domain;
using Progix.Modules.Taches.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Taches.Endpoints;

/// <param name="Heure">« HH:mm », facultative, avec une échéance seulement.</param>
/// <param name="ResponsableId">Absent : soi-même à la création, inchangé à la modification.</param>
/// <param name="Cle">Clé de création donnée par l'écran : le même envoi répété rend la même tâche.</param>
/// <param name="Version">Version lue par l'écran, exigée à la modification.</param>
public record TacheInput(string? Titre, string? Description, Guid? ProjetId, DateOnly? Echeance, string? Heure, string? Priorite, Guid? ResponsableId, List<Guid>? ActeurIds, Guid? Cle, int? Version);

public record EtatTacheInput(string? Etat, string? Motif);
public record CommentaireTacheInput(string? Texte);

/// <param name="Portee">miennes, confiees, participe ; sinon toutes les tâches visibles.</param>
/// <param name="Etat">Absent : en attente et en cours ; « toutes » ; ou un état.</param>
/// <param name="Echeance">retard, aujourdhui, semaine (sept jours, aujourd'hui compris), sans_date.</param>
public record FiltresTaches(string? Portee, string? Etat, Guid? Projet, string? Echeance, string? Priorite, string? Q, DateOnly? Du, DateOnly? Au);

/// <summary>
/// Mes tâches (décidé le 2026-12-24), ouvertes à toute personne connectée. Toute lecture part de <see cref="TachesDbContext.Visibles"/> :
/// une tâche dont on n'est ni créateur, ni responsable, ni acteur secondaire répond 404, directeur et administrateur compris.
/// </summary>
public static class TachesEndpoints
{
    private const int CalendrierMax = 1000;
    private const string VersionDepassee = "Cette tâche vient d'être modifiée par une autre personne : fermez-la et rouvrez-la avant d'enregistrer.";

    private static IResult Conflit(string message) => Results.Conflict(new { message });
    private static IResult Interdit(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/taches").WithTags("Mes tâches").RequireAuthorization();

        // Personnes à taguer (nom et fonction seulement), et projets des tâches visibles, pour le filtre.
        g.MapGet("/referentiel", async (TachesDbContext db, IUtilisateursLookup users, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var ids = await db.Visibles(user.UserId()).Where(t => t.ProjetId != null).Select(t => t.ProjetId!.Value).Distinct().ToListAsync();
            return Results.Ok(new
            {
                personnes = (await users.ActifsAsync()).Select(u => new { id = u.Id, nom = u.Nom, fonction = u.Fonction }),
                projets = (await projets.ProjetsAsync(ids)).Values.Where(p => user.VoitEntite(p.Entite)).OrderBy(p => p.Code).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle }),
                etats = EtatsTache.Labels.Select(e => new { code = e.Key, label = e.Value }),
                priorites = PrioritesTache.Labels.Select(p => new { code = p.Key, label = p.Value }),
            });
        });

        g.MapGet("/projets", async (IProjetsConsultables projets, ClaimsPrincipal user, string? q) =>
            Results.Ok((await projets.ChercherAsync(user, q, 8)).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle })));

        // Pastille du menu : en retard ou du jour, comme responsable ou acteur.
        g.MapGet("/a-traiter", async (TachesDbContext db, ClaimsPrincipal user) =>
        {
            var jour = HeureMaroc.Aujourdhui;
            return Results.Ok(new { taches = await Suivies(db, user.UserId()).CountAsync(t => EtatsTache.Ouvertes.Contains(t.Etat) && t.Echeance <= jour) });
        });

        g.MapGet("/aujourdhui", async (TachesDbContext db, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var maintenant = HeureMaroc.Maintenant;
            var jour = DateOnly.FromDateTime(maintenant);
            var debut = HeureMaroc.DebutUtc(jour);
            var suivies = Suivies(db, moi);
            var ouvertes = suivies.Where(t => EtatsTache.Ouvertes.Contains(t.Etat));
            var retards = EnRetard(ouvertes, maintenant);
            Task<List<object>> Lire(IQueryable<Tache> q) => VuesTaches.LignesAsync(q.Take(CalendrierMax), db, projets, user);
            return Results.Ok(new
            {
                aujourdhui = await Lire(Trier(ouvertes.Where(t => t.Echeance == jour).Except(retards))),
                retard = await Lire(Trier(retards)),
                enCours = await Lire(Trier(ouvertes.Where(t => t.Etat == EtatsTache.EnCours && t.Echeance == null))),
                terminees = await Lire(suivies.Where(t => t.Etat == EtatsTache.Realisee && t.TermineeLe >= debut).OrderByDescending(t => t.TermineeLe)),
                jour,
            });
        });

        // Liste paginée ; avec « du » et « au », la période choisie. Le calendrier demande toute sa période d'un coup.
        g.MapGet("/", async (TachesDbContext db, IProjetsLookup projets, ClaimsPrincipal user, [AsParameters] FiltresTaches f, bool calendrier = false, int page = 1, int pageSize = 50) =>
        {
            var moi = user.UserId();
            var maintenant = HeureMaroc.Maintenant;
            var jour = DateOnly.FromDateTime(maintenant);
            page = Math.Max(1, page);
            pageSize = calendrier ? CalendrierMax : Math.Clamp(pageSize, 1, 100);
            var query = f.Portee switch
            {
                "miennes" => db.Visibles(moi).Where(t => t.ResponsableId == moi),
                "confiees" => db.Visibles(moi).Where(t => t.CreateurId == moi && t.ResponsableId != moi),
                "participe" => db.Visibles(moi).Where(t => t.Acteurs.Any(a => a.UserId == moi)),
                _ => db.Visibles(moi),
            };
            if (f.Projet is Guid pid) query = query.Where(t => t.ProjetId == pid);
            if (!string.IsNullOrWhiteSpace(f.Priorite)) query = query.Where(t => t.Priorite == f.Priorite);
            if (!string.IsNullOrWhiteSpace(f.Q))
            {
                var like = $"%{f.Q.Trim()}%";
                // Le projet se cherche parmi ceux des tâches déjà visibles : le résultat ne dit rien des autres.
                // Le nom d'un projet de l'autre société reste caché à un compte limité, recherche comprise.
                var lies = (await projets.ProjetsAsync(await projets.RechercherAsync(f.Q))).Values.Where(p => user.VoitEntite(p.Entite)).Select(p => p.Id).ToList();
                query = query.Where(t => EF.Functions.ILike(t.Titre, like) || EF.Functions.ILike(t.Description ?? "", like) || EF.Functions.ILike(t.ResponsableNom, like)
                    || EF.Functions.ILike(t.CreateurNom, like) || t.Acteurs.Any(a => EF.Functions.ILike(a.UserNom, like)) || lies.Contains(t.ProjetId!.Value));
            }
            // Compteurs calculés avant les filtres d'état et d'échéance, qu'ils servent à choisir.
            var ouvertes = query.Where(t => EtatsTache.Ouvertes.Contains(t.Etat));
            var compteurs = new { retard = await EnRetard(ouvertes, maintenant).CountAsync(), aujourdhui = await ouvertes.CountAsync(t => t.Echeance == jour) };

            if (string.IsNullOrWhiteSpace(f.Etat)) query = ouvertes;
            else if (f.Etat != "toutes") query = query.Where(t => t.Etat == f.Etat);
            var fin = jour.AddDays(6);
            query = f.Echeance switch
            {
                "retard" => EnRetard(query.Where(t => EtatsTache.Ouvertes.Contains(t.Etat)), maintenant),
                "aujourdhui" => query.Where(t => t.Echeance == jour),
                "semaine" => query.Where(t => t.Echeance >= jour && t.Echeance <= fin),
                "sans_date" => query.Where(t => t.Echeance == null),
                _ => query,
            };
            if (f.Du is DateOnly du) query = query.Where(t => t.Echeance >= du);
            if (f.Au is DateOnly au) query = query.Where(t => t.Echeance <= au);
            return Results.Ok(new
            {
                items = await VuesTaches.LignesAsync(Trier(query).Skip((page - 1) * pageSize).Take(pageSize), db, projets, user),
                total = await query.CountAsync(), page, pageSize, compteurs, aujourdhui = jour,
            });
        });

        g.MapPost("/", async (TacheInput input, Contexte c) =>
        {
            var moi = c.User.UserId();
            var cle = input.Cle ?? Guid.NewGuid();
            Task<Guid> Existante() => c.Db.Taches.Where(t => t.CreateurId == moi && t.CleCreation == cle).Select(t => t.Id).FirstOrDefaultAsync();
            if (await Existante() is var deja && deja != Guid.Empty) return Results.Ok(await c.DetailAsync(deja));
            var t = new Tache { CreateurId = moi, CreateurNom = c.User.UserName(), CleCreation = cle };
            var erreurs = await AppliquerAsync(t, input, c);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            c.Db.Taches.Add(t);
            try { await c.Db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Le même envoi, arrivé en double au même instant.
                c.Db.ChangeTracker.Clear();
                return Results.Ok(await c.DetailAsync(await Existante()));
            }
            c.Annoncer(t.Id, t.Concernes());
            return Results.Created($"/api/taches/{t.Id}", await c.DetailAsync(t.Id));
        });

        g.MapGet("/{id:guid}", async (Guid id, Contexte c) =>
            await c.Db.Visibles(c.User.UserId()).AnyAsync(t => t.Id == id) ? Results.Ok(await c.DetailAsync(id)) : Results.NotFound());

        g.MapPut("/{id:guid}", (Guid id, TacheInput input, Contexte c) => c.AgirAsync(id, async t =>
        {
            if (!t.Gere(c.User.UserId())) return Interdit("Seuls le créateur et le responsable modifient cette tâche.");
            if (input.Version != t.Version) return Conflit(VersionDepassee);
            if (t.RefusModifier() is { } refus) return Conflit(refus);
            var erreurs = await AppliquerAsync(t, input, c);
            return erreurs.Count > 0 ? Results.ValidationProblem(erreurs) : null;
        }));

        g.MapPost("/{id:guid}/etat", (Guid id, EtatTacheInput input, Contexte c) => c.AgirAsync(id, t =>
        {
            var moi = c.User.UserId();
            var vers = input.Etat ?? "";
            var motif = string.IsNullOrWhiteSpace(input.Motif) ? null : input.Motif.Trim();
            IResult? refus = !t.PeutPasser(moi, vers) ? Interdit("Un acteur secondaire peut seulement commencer ou réaliser cette tâche.")
                : vers == t.Etat ? Inchangee
                : t.RefusPasser(vers) is { } r ? Conflit(r)
                : motif?.Length > Tache.MotifMax ? Conflit($"Le motif compte au plus {Tache.MotifMax} caractères.") : null;
            if (refus is null) t.Passer(vers, moi, c.User.UserName(), motif);
            return Task.FromResult(refus);
        }));

        // « Annuler » affiché quelques secondes après avoir coché une tâche : seulement pour qui vient de la réaliser.
        g.MapPost("/{id:guid}/annuler-realisation", (Guid id, Contexte c) => c.AgirAsync(id, t =>
        {
            if (!t.PeutRevenir(c.User.UserId(), DateTime.UtcNow)) return Task.FromResult<IResult?>(Conflit("Il est trop tard pour revenir en arrière : le créateur ou le responsable peut rouvrir la tâche."));
            t.Revenir();
            return Task.FromResult<IResult?>(null);
        }));

        g.MapPost("/{id:guid}/commentaires", async (Guid id, CommentaireTacheInput input, Contexte c) =>
        {
            var moi = c.User.UserId();
            var tache = await c.Db.Visibles(moi).AsNoTracking().Include(t => t.Acteurs).FirstOrDefaultAsync(t => t.Id == id);
            if (tache is null) return Results.NotFound();
            var texte = input.Texte?.Trim() ?? "";
            if (texte.Length is 0 or > Tache.TexteMax)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["texte"] = [texte.Length == 0 ? "Écrivez un commentaire." : $"Au plus {Tache.TexteMax} caractères."] });
            c.Db.Commentaires.Add(new CommentaireTache { TacheId = id, AuteurId = moi, AuteurNom = c.User.UserName(), Texte = texte });
            await c.Db.SaveChangesAsync();
            c.Annoncer(id, tache.Concernes());
            return Results.Ok(await c.DetailAsync(id));
        });

        // Tâche ouverte à l'écran : ses avis s'effacent de la cloche de cette personne.
        g.MapPost("/{id:guid}/lue", async (Guid id, Contexte c) =>
        {
            var moi = c.User.UserId();
            if (!await c.Db.Visibles(moi).AnyAsync(t => t.Id == id)) return Results.NotFound();
            await c.Db.MarquerLueAsync(id, moi);
            c.AnnoncerLecture(moi);
            return Results.NoContent();
        });
    }

    /// <summary>Tâches que la personne doit faire ou suivre : responsable ou acteur, sans celles qu'elle a seulement créées.</summary>
    internal static IQueryable<Tache> Suivies(TachesDbContext db, Guid moi) => db.Visibles(moi).Where(t => t.ResponsableId == moi || t.Acteurs.Any(a => a.UserId == moi));

    /// <summary>Même règle que <see cref="AlerteTache.Pour"/>, écrite pour la base, sur des tâches ouvertes.</summary>
    private static IQueryable<Tache> EnRetard(IQueryable<Tache> ouvertes, DateTime maintenant)
    {
        var jour = DateOnly.FromDateTime(maintenant);
        var heure = TimeOnly.FromDateTime(maintenant);
        return ouvertes.Where(t => t.Echeance < jour || (t.Echeance == jour && t.Heure < heure));
    }

    /// <summary>Ouvertes d'abord, par échéance (sans date à la fin), heure puis priorité ; ensuite les terminées, les plus récentes d'abord.</summary>
    private static IOrderedQueryable<Tache> Trier(IQueryable<Tache> q) => q.OrderBy(t => t.TermineeLe == null ? 0 : 1).ThenByDescending(t => t.TermineeLe)
        .ThenBy(t => t.Echeance).ThenBy(t => t.Heure).ThenBy(t => t.Priorite == PrioritesTache.Haute ? 0 : t.Priorite == PrioritesTache.Normale ? 1 : 2).ThenBy(t => t.CreatedAt);

    /// <summary>Réponse convenue d'un geste sans effet (second clic) : la tâche est rendue telle quelle.</summary>
    private static readonly IResult Inchangee = Results.Empty;

    /// <summary>Ce qu'il faut pour agir sur une tâche : elle est verrouillée, relue si la personne la voit, puis rendue à jour.</summary>
    internal sealed record Contexte(TachesDbContext Db, IUtilisateursLookup Users, IProjetsLookup Projets, IProjetsConsultables Consultables, BusChangements Bus, ClaimsPrincipal User, string? Fenetre)
    {
        /// <summary>Liaison des paramètres des routes : tout vient des services et de la requête.</summary>
        public static ValueTask<Contexte?> BindAsync(HttpContext http)
        {
            T S<T>() where T : notnull => (T)http.RequestServices.GetService(typeof(T))!;
            return ValueTask.FromResult<Contexte?>(new(S<TachesDbContext>(), S<IUtilisateursLookup>(), S<IProjetsLookup>(), S<IProjetsConsultables>(), S<BusChangements>(), http.User, http.Request.Headers["X-Progix-Fenetre"].FirstOrDefault()));
        }

        public Task<object> DetailAsync(Guid id) => VuesTaches.DetailAsync(id, Db, Projets, Consultables, User);

        /// <summary>Prévient en direct les seules personnes de la tâche. L'identifiant suffit : ni titre, ni projet.</summary>
        public void Annoncer(Guid id, HashSet<Guid> personnes) =>
            Bus.Publier(new Changement(["type:Tache", $"Tache:{id}"], User.UserId().ToString(), Fenetre) { Destinataires = personnes });

        /// <summary>Tâche lue : la cloche de cette personne suit, sur toutes ses fenêtres.</summary>
        public void AnnoncerLecture(Guid moi) => Bus.Publier(new Changement(["type:LectureTache"], moi.ToString()) { Destinataires = new HashSet<Guid> { moi } });

        /// <param name="appliquer">Modifie la tâche, ou renvoie la réponse du refus.</param>
        public async Task<IResult> AgirAsync(Guid id, Func<Tache, Task<IResult?>> appliquer)
        {
            await using var tx = await Db.Database.BeginTransactionAsync();
            await Db.VerrouillerAsync(id);
            var t = await Db.Visibles(User.UserId()).Include(x => x.Acteurs).FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            var personnes = t.Concernes();
            var refus = await appliquer(t);
            if (refus is not null) return ReferenceEquals(refus, Inchangee) ? Results.Ok(await DetailAsync(id)) : refus;
            t.Version++;
            t.UpdatedAt = DateTime.UtcNow;
            await Db.SaveChangesAsync();
            await tx.CommitAsync();
            // Une personne retirée est prévenue une dernière fois : son écran referme la tâche.
            personnes.UnionWith(t.Concernes());
            Annoncer(id, personnes);
            return Results.Ok(await DetailAsync(id));
        }
    }

    private static string? Texte(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static async Task<Dictionary<string, string[]>> AppliquerAsync(Tache t, TacheInput i, Contexte c)
    {
        var e = new Dictionary<string, string[]>();
        var moi = c.User.UserId();
        var titre = i.Titre?.Trim() ?? "";
        if (titre.Length == 0) e["titre"] = ["Le titre est obligatoire."];
        if (titre.Length > Tache.TitreMax) e["titre"] = [$"Au plus {Tache.TitreMax} caractères."];
        if (i.Description?.Trim().Length > Tache.TexteMax) e["description"] = [$"Au plus {Tache.TexteMax} caractères."];
        var priorite = Texte(i.Priorite) ?? PrioritesTache.Normale;
        if (!PrioritesTache.Labels.ContainsKey(priorite)) e["priorite"] = ["Priorité inconnue."];
        if (i.Echeance is { Year: < 2000 or > 2100 }) e["echeance"] = ["Date invalide."];
        TimeOnly? heure = null;
        if (Texte(i.Heure) is { } h)
        {
            if (!TimeOnly.TryParseExact(h, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue)) e["heure"] = ["Heure invalide."];
            else if (i.Echeance is null) e["heure"] = ["Choisissez d'abord le jour de l'échéance."];
            else heure = lue;
        }
        // Un projet déjà lié se garde, même par qui n'y a pas accès ; un projet refusé ne dit pas s'il existe.
        if (i.ProjetId is Guid p && p != t.ProjetId && (await c.Consultables.ParmiAsync(c.User, [p])).Count == 0) e["projetId"] = ["Projet introuvable."];

        // Personnes : les nouvelles doivent être actives, celles déjà sur la tâche restent.
        var ancien = t.ResponsableId;
        var responsable = i.ResponsableId ?? (ancien == Guid.Empty ? moi : ancien);
        var voulus = (i.ActeurIds ?? []).Where(a => a != responsable).Distinct().ToList();
        var nouveaux = voulus.Where(a => t.Acteurs.All(x => x.UserId != a)).ToList();
        var actifs = responsable != ancien || nouveaux.Count > 0 ? (await c.Users.ActifsAsync()).ToDictionary(u => u.Id, u => u.Nom) : [];
        if (responsable != ancien && !actifs.ContainsKey(responsable)) e["responsableId"] = ["Personne introuvable ou inactive."];
        if (nouveaux.Any(a => !actifs.ContainsKey(a))) e["acteurIds"] = ["Personne introuvable ou inactive."];
        if (e.Count > 0) return e;

        t.Titre = titre;
        t.Description = Texte(i.Description);
        t.Priorite = priorite;
        t.ProjetId = i.ProjetId;
        if (t.Echeance != i.Echeance || t.Heure != heure)
        {
            t.Echeance = i.Echeance;
            t.Heure = heure;
            t.EcheanceFixeeLe = i.Echeance is null ? null : DateTime.UtcNow;
        }
        if (responsable != ancien)
        {
            t.ResponsableId = responsable;
            t.ResponsableNom = actifs[responsable];
            t.DesigneLe = DateTime.UtcNow;
            t.DesigneParId = moi;
            t.DesignePar = c.User.UserName();
        }
        t.Acteurs.RemoveAll(a => !voulus.Contains(a.UserId));
        var ajouts = nouveaux.Select(a => new ActeurTache { TacheId = t.Id, UserId = a, UserNom = actifs[a], AjouteParId = moi, AjoutePar = c.User.UserName() }).ToList();
        if (ancien == Guid.Empty) t.Acteurs.AddRange(ajouts); else c.Db.Acteurs.AddRange(ajouts);
        return e;
    }
}
