using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Chiffres du menu : dalles qui restent à traiter dans Étude, Exécution, Chantier et Logistique.
/// L'ingénieur, le dessinateur et le chef de chantier comptent ce qui est à leur nom ; les autres fonctions, le total.
/// </summary>
public static class ATraiterEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapATraiter(app);

        // Notifications du navigateur : avis de changement d'étape survenus depuis une date, pour la personne connectée.
        // Rien n'est stocké : les avis se déduisent de l'étape en cours de chaque dalle. Fenêtre limitée à sept jours.
        app.MapGet("/api/notifications/etapes", async (DateTime? depuis, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            var plancher = maintenant.AddDays(-7);
            var apres = depuis is DateTime dt && dt.ToUniversalTime() > plancher ? dt.ToUniversalTime() : plancher;
            var moi = user.UserId();
            var nom = user.UserName();
            Func<string, bool> peut = f => user.Peut(f);

            var dalles = from d in db.Dalles.AsNoTracking()
                         join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                         where !p.Supprime && !p.Bloque && d.EtapesFaites < Etapes.Total
                         select new { d, p };
            // Ingénieur, dessinateur et chef de chantier : seulement les projets ou les dalles où ils sont affectés.
            if (user.SeulementAffectations())
            {
                var etudes = db.AffectationsEtude.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi);
                var executions = db.AffectationsExecution.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi);
                var projets = db.Affectations.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi).Select(a => a.ProjetId);
                // Chef de région : les projets des chefs de chantier de sa région.
                var region = PerimetreChantier.Projets(db, moi);
                dalles = dalles.Where(x => projets.Contains(x.p.Id) || region.Contains(x.p.Id) || etudes.Any(a => a.DalleId == x.d.Id) || executions.Any(a => a.DalleId == x.d.Id));
            }
            var liste = await dalles.ToListAsync();
            var ids = liste.Select(x => x.d.Id).ToList();
            var etapes = await db.Etapes.AsNoTracking().Where(e => ids.Contains(e.DalleId)).ToListAsync();
            var traces = await db.EtapeTraces.AsNoTracking().Where(t => ids.Contains(t.DalleId) && t.CreatedAt > plancher).ToListAsync();

            var envois = (await db.EnvoisBct.AsNoTracking().Where(e => ids.Contains(e.DalleId)).ToListAsync()).ToLookup(e => e.DalleId);
            var mesDalles = (await db.AffectationsExecution.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi).Select(a => a.DalleId).ToListAsync()).ToHashSet();
            var projetsIngenieur = await db.Affectations.AsNoTracking().Where(a => a.Fin == null && a.UserId == moi && a.Fonction == Fonctions.Ingenieur).GroupBy(a => a.ProjetId)
                .Select(g => new { g.Key, Le = g.Max(a => a.CreatedAt) }).ToDictionaryAsync(x => x.Key, x => x.Le);
            // Plans d'exécution : seules les dalles pas encore validées par le bureau de contrôle ont une suite à annoncer. Les autres activités ont leur propre contrôle.
            bool EnPlans(Projet p, Dalle d) => p.Activite == Activites.PostTension && d.EtapesFaites < Etapes.ValidationBct;
            var enPlans = liste.Where(x => EnPlans(x.p, x.d)).Select(x => x.d).ToList();
            var plans = await DossierPlans.ChargerAsync(db, fichiers, enPlans);
            // Qui réceptionne le coffrage sans suivre les chantiers (responsable logistique) le fait depuis la page Logistique ; les autres, depuis le suivi du chantier.
            var magasin = LogistiqueEndpoints.PeutReceptionner(user) && !user.Peut(Droits.Chantier);
            var chefDessin = user.DirigeLeDessin();

            var items = new List<(DateTime Le, object Vue)>();
            foreach (var x in liste)
            {
                var n = x.d.EtapesFaites + 1;
                var etape = etapes.FirstOrDefault(e => e.DalleId == x.d.Id && e.Numero == n);
                // Début de l'étape en cours : fin de la précédente, création de la dalle, ou déverrouillage plus récent.
                var debut = n == 1 ? (x.d.CreatedAt, (string?)null) : NotificationsEtapes.DerniereAction(etapes.FirstOrDefault(e => e.DalleId == x.d.Id && e.Numero == n - 1)) ?? (x.d.CreatedAt, null);
                var trace = traces.Where(t => t.DalleId == x.d.Id && t.Numero == n).OrderByDescending(t => t.CreatedAt).FirstOrDefault();
                var rouverte = trace is not null && trace.CreatedAt > debut.Item1;
                if (rouverte) debut = (trace!.CreatedAt, trace.Par);
                var circuit = NotificationsEtapes.PourBct(x.d.EtapesFaites, envois[x.d.Id].ToList(), debut, rouverte && n == Etapes.ValidationBct, peut, chefDessin || mesDalles.Contains(x.d.Id) || projetsIngenieur.ContainsKey(x.p.Id),
                    EnPlans(x.p, x.d) ? plans.Situation(x.d.Id).Code : SituationPlans.Partis);
                var avant = !EnPlans(x.p, x.d) ? [] : NotificationsEtapes.PourPlans(plans.Situation(x.d.Id), plans.Version(x.d.Id), plans.Fichiers(x.d.Id), plans.Controles(x.d.Id).Count,
                    envois[x.d.Id].Max(e => e.ReponseSaisieLe), projetsIngenieur.TryGetValue(x.p.Id, out var ingenieurDepuis) ? ingenieurDepuis : null, chefDessin || mesDalles.Contains(x.d.Id), peut);
                foreach (var a in NotificationsEtapes.Pour(n, etape, debut, rouverte, peut).Concat(circuit)
                    .Concat(NotificationsEtapes.PourFichiers(x.d, etapes.FirstOrDefault(e => e.DalleId == x.d.Id && e.Numero == 1), peut)).Concat(avant)
                    .Concat(chefDessin || mesDalles.Contains(x.d.Id) ? NotificationsEtapes.PourDessin(EnPlans(x.p, x.d) ? plans.Version(x.d.Id) : null,
                        etapes.FirstOrDefault(e => e.DalleId == x.d.Id && e.Numero == 1), etapes.FirstOrDefault(e => e.DalleId == x.d.Id && e.Numero == Etapes.ValidationBct), envois[x.d.Id].ToList()) : []))
                {
                    // Pas d'avis pour sa propre action, ni pour ce qui est plus ancien que la date demandée.
                    if (a.Le <= apres || a.Par == nom) continue;
                    items.Add((a.Le, new
                    {
                        id = $"{x.d.Id:N}-{a.Cle ?? $"{a.Numero}-{a.Genre}-{a.Le.Ticks}"}", genre = a.Genre, le = a.Le, titre = Titre(x.p, x.d), texte = a.Texte,
                        par = a.Par, lien = a.Numero == Etapes.ReceptionCoffrage && magasin ? LiensProjet.Reception(x.d.Id) : LiensProjet.Dalle(x.p.Id, x.d.Id, a.Numero), projetId = x.p.Id, dalleId = x.d.Id, etape = a.Numero,
                    }));
                }
            }
            // Affectations reçues : étude ou exécution d'une dalle, équipe d'un projet. On n'est pas prévenu de s'être affecté soi-même.
            var mesEtudes = await (from a in db.AffectationsEtude.AsNoTracking() join d in db.Dalles.AsNoTracking() on a.DalleId equals d.Id join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                                   where a.UserId == moi && a.Fin == null && a.CreatedAt > apres && !p.Supprime select new { a.Id, a.CreatedAt, a.AffectePar, d, p }).ToListAsync();
            var mesExecutions = await (from a in db.AffectationsExecution.AsNoTracking() join d in db.Dalles.AsNoTracking() on a.DalleId equals d.Id join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                                       where a.UserId == moi && a.Fin == null && a.CreatedAt > apres && !p.Supprime select new { a.Id, a.CreatedAt, a.AffectePar, d, p }).ToListAsync();
            var mesProjets = await (from a in db.Affectations.AsNoTracking() join p in db.Projets.AsNoTracking().DeLaSociete(user) on a.ProjetId equals p.Id
                                    where a.UserId == moi && a.Fin == null && a.CreatedAt > apres && !p.Supprime select new { a.Id, a.CreatedAt, a.Fonction, p }).ToListAsync();
            object Affectation(Guid id, DateTime le, string titre, string texte, string? par, string lien) =>
                new { id = $"{id:N}-affectation", genre = NotificationsEtapes.Affecte, le, titre, texte, par, lien };
            items.AddRange(mesEtudes.Where(x => x.AffectePar != nom).Select(x => (x.CreatedAt,
                Affectation(x.Id, x.CreatedAt, Titre(x.p, x.d), "Vous êtes affecté à l'étude de cette dalle.", x.AffectePar, "/etudes"))));
            items.AddRange(mesExecutions.Where(x => x.AffectePar != nom).Select(x => (x.CreatedAt,
                Affectation(x.Id, x.CreatedAt, Titre(x.p, x.d), "Vous êtes affecté à l'exécution de cette dalle.", x.AffectePar, "/execution"))));
            items.AddRange(mesProjets.Select(x => (x.CreatedAt,
                Affectation(x.Id, x.CreatedAt, $"{x.p.Code} · {x.p.Libelle}", Fonctions.Labels.TryGetValue(x.Fonction, out var role) ? $"Vous êtes affecté à ce projet comme {role.ToLowerInvariant()}." : "Vous êtes affecté à ce projet.", null, $"/projets/{x.p.Id}"))));

            // Dessinateur en chef : l'affectation des autres dessinateurs, tant que les plans ne sont pas validés.
            if (chefDessin)
                items.AddRange((await (from a in db.AffectationsExecution.AsNoTracking() join d in db.Dalles.AsNoTracking() on a.DalleId equals d.Id join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                                       where a.UserId != moi && a.AffectePar != nom && a.Fin == null && a.CreatedAt > apres && !p.Supprime && !p.Bloque && d.EtapesFaites < Etapes.ValidationBct
                                       select new { a.Id, a.CreatedAt, a.AffectePar, a.UserNom, d, p }).ToListAsync())
                    .Select(x => (x.CreatedAt, AvisDalle($"{x.Id:N}-dessinateur", NotificationsEtapes.Dessin, x.CreatedAt, x.p, x.d, $"{x.UserNom} est affecté à l'exécution de cette dalle.", x.AffectePar, 1))));

            // Remarques sur une dalle : son dessinateur, et le dessinateur en chef pour les projets de plans d'exécution ; seulement aux niveaux qu'ils peuvent lire, jamais ceux du devis.
            var niveaux = new[] { NiveauxRemarque.PreExecution, NiveauxRemarque.Execution }.Where(n => user.Peut(NiveauxRemarque.Fonctionnalite(n))).ToList();
            var dessin = PerimetreDessin.Projets(db, user).Select(p => p.Id);
            var remarques = await (from r in db.RemarquesDalles.AsNoTracking() join d in db.Dalles.AsNoTracking() on r.DalleId equals d.Id join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                                   where r.AuteurId != moi && r.CreatedAt > apres && niveaux.Contains(r.Niveau) && !p.Supprime && (mesDalles.Contains(d.Id) || (chefDessin && dessin.Contains(p.Id)))
                                   select new { r, d, p }).ToListAsync();
            items.AddRange(remarques.Select(x => (x.r.CreatedAt, AvisDalle($"{x.r.Id:N}-remarque", NotificationsEtapes.Remarque, x.r.CreatedAt, x.p, x.d, $"Remarque : {AvisMessagesEndpoints.Extrait(x.r.Texte)}", x.r.AuteurNom, 1, LiensProjet.Remarque(x.p.Id, x.d.Id, x.r.Niveau)))));

            return Results.Ok(new { maintenant, items = items.OrderByDescending(i => i.Le).Take(50).Select(i => i.Vue) });

            // Le niveau d'abord, puis le projet et la référence (2026-12-25).
            static string Titre(Projet p, Dalle d) => NomDalle.Titre($"{p.Code}-{d.Suffixe}", d.Emplacement, p.Libelle);

            static object AvisDalle(string id, string genre, DateTime le, Projet p, Dalle d, string texte, string? par, int etape, string? lien = null) =>
                new { id, genre, le, titre = Titre(p, d), texte, par, lien = lien ?? LiensProjet.Dalle(p.Id, d.Id, etape), projetId = p.Id, dalleId = d.Id };
        }).WithTags("Tableau de bord").RequireAuthorization();
    }

    private static void MapATraiter(IEndpointRouteBuilder app) =>
        app.MapGet("/api/a-traiter", async (ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var dalles = from d in db.Dalles.AsNoTracking() join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id where !p.Supprime select d;
            var r = new Dictionary<string, int>();

            // Étude : études non terminées ; pour un ingénieur, celles où il est affecté.
            if (user.Peut(Droits.Etudes))
            {
                var actives = db.AffectationsEtude.AsNoTracking().Where(a => a.Fin == null);
                var ouvertes = dalles.Where(d => d.EtudeTermineeLe == null);
                r[Habilitations.Etude] = user.SeulementAffectations()
                    ? await ouvertes.CountAsync(d => actives.Any(a => a.DalleId == d.Id && a.UserId == moi))
                    : await ouvertes.CountAsync();
            }

            // Exécution : dalles sans dossier ou au dossier en cours ; pour un dessinateur, celles où il est affecté.
            if (user.Peut(Droits.Execution))
            {
                var actives = db.AffectationsExecution.AsNoTracking().Where(a => a.Fin == null);
                var derniers = db.VersionsPlans.AsNoTracking().Where(v => !db.VersionsPlans.Any(w => w.DalleId == v.DalleId && w.Lettre > v.Lettre));
                var ouvertes = dalles.Select(d => new { d.Id, Dossier = derniers.Where(v => v.DalleId == d.Id).Select(v => v.Etat).FirstOrDefault() })
                    .Where(x => x.Dossier == null || x.Dossier == ExecutionDalle.EnCours);
                r[Habilitations.Execution] = user.SeulementAffectations()
                    ? await ouvertes.CountAsync(x => actives.Any(a => a.DalleId == x.Id && a.UserId == moi))
                    : await ouvertes.CountAsync();
            }

            // Chantier : dalles dont les étapes ne sont pas toutes faites ; pour un chef de chantier, celles de ses projets.
            if (user.Peut(Droits.Chantier))
            {
                var visibles = PerimetreChantier.Projets(db, moi);
                var ouvertes = dalles.Where(d => d.EtapesFaites < Etapes.Total);
                r[Habilitations.Chantier] = user.Peut(Droits.ChantierAffectation)
                    ? await ouvertes.CountAsync()
                    : await ouvertes.CountAsync(d => visibles.Contains(d.ProjetId));
            }

            // Logistique : commandes usine à créer.
            // Le gestionnaire de stock voit les commandes à préparer ; les autres, les commandes usine à créer.
            if (user.Peut(Droits.CommandePreparation) && !user.Peut(Droits.CommandeSaisie))
                r[Habilitations.Logistique] = await (from c in db.CommandesUsine.AsNoTracking()
                    join e in db.Etapes.AsNoTracking() on new { c.DalleId, Numero = Etapes.CommandeUsine } equals new { e.DalleId, e.Numero }
                    join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                    join p in db.Projets.AsNoTracking().DeLaSociete(user) on d.ProjetId equals p.Id
                    where e.FaitLe != null && c.AnnuleeLe == null && c.FabricationLe == null
                        && (c.Numero > 1 || (e.ValidationTechniqueLe != null && e.ValidationAdministrativeLe != null))
                    select c.Id).CountAsync();
            else if (user.Peut(Droits.Logistique))
                r[Habilitations.Logistique] = await LogistiqueEndpoints.DallesACommander(db, user).CountAsync();
            // S'y ajoutent les coffrages, pour qui les réceptionne (2026-12-25).
            if (user.Peut(Droits.Logistique) && LogistiqueEndpoints.Receptionne(user))
                r[Habilitations.Logistique] = r.GetValueOrDefault(Habilitations.Logistique) + await LogistiqueEndpoints.DallesAReceptionner(db, user).CountAsync();

            return Results.Ok(r);
        }).WithTags("Tableau de bord").RequireAuthorization();
}
