using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Paramètres commerciaux (/api/commercial/parametres) : régions commerciales, équipe, listes (sources, segments, produits d'intérêt, motifs de
/// perte, natures de service), services des réclamations et leurs fonctions, concurrents et délais. Réglés par le directeur commercial (et le chef
/// de projet) avec la seule fonctionnalité « com_parametres », sans le droit « parametrage » (réserve C11).
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// La lecture des référentiels (<c>/referentiels</c>) est ouverte à toute personne connectée : les listes se lisent quel que soit le niveau.
/// </summary>
public static class ParametresEndpoints
{
    public static readonly string[] TypesDeListe =
        [TypesListe.Source, TypesListe.Segment, TypesListe.Produit, TypesListe.MotifPerte, TypesListe.NatureService];

    // Bornes des délais : des nombres entiers positifs, d'une taille raisonnable.
    private const int MaxHeures = 8760, MaxJours = 365, MaxMois = 120;

    public record NomRegion(string? Nom, bool? Actif);
    public record Ordre(List<Guid>? Ids);
    public record ReglageMembre(Guid? RegionId, string? Initiales, bool? DansStatistiques);
    public record SaisieValeur(string? Libelle, bool? Actif, string? Activite, Guid? CategorieArticleId);
    public record SaisieService(string? Libelle, bool? Actif, List<string>? Fonctions);
    public record SaisieConcurrent(string? Nom, string? Ville);
    public record SaisieDelais(int? HeuresH24, int? HeuresH48, int? HeuresPlus48h, int? JoursVerification, int? JoursActions, int? MoisConservationAvis);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/parametres").WithTags("Commercial : paramètres").RequireAuthorization();

        // Référentiels pour les formulaires des autres écrans : toute personne connectée, valeurs inactives comprises (pour afficher l'existant).
        g.MapGet("/referentiels", async (CommercialDbContext db) => Results.Ok(new
        {
            listes = await Listes(db, false),
            regions = await db.Regions.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Nom).Select(r => new { id = r.Id, nom = r.Nom, actif = r.Actif }).ToListAsync(),
            equipe = await db.Equipe.AsNoTracking().OrderBy(m => m.Nom).Select(m => new { userId = m.UserId, nom = m.Nom, regionId = m.RegionId, initiales = m.Initiales, dansStatistiques = m.DansStatistiques }).ToListAsync(),
            services = await db.Services.AsNoTracking().OrderBy(s => s.Ordre).Select(s => new { code = s.Code, libelle = s.Libelle, actif = s.Actif }).ToListAsync(),
            concurrents = await db.Concurrents.AsNoTracking().OrderBy(c => c.Nom).Select(c => new { id = c.Id, nom = c.Nom, ville = c.Ville }).ToListAsync(),
            delais = await Delais(db),
        }));

        var lire = g.MapGroup("").Exige(Droits.ComParametres);
        var ecrire = g.MapGroup("").Exige(Droits.ComParametres, Droits.Modification);

        // ---------- Vue d'ensemble de l'écran

        lire.MapGet("/", async (CommercialDbContext db, IUtilisateursLookup users, IProjetsLookup projets, IEnumerable<ICategoriesArticlesLookup> categories, System.Security.Claims.ClaimsPrincipal user) =>
        {
            var usagesRegion = await UsagesRegions(db);
            var membres = await db.Equipe.AsNoTracking().OrderBy(m => m.Nom).ToListAsync();
            var enEquipe = membres.Select(m => m.UserId).ToHashSet();
            var disponibles = (await users.ParQualiteAsync(Droits.QualiteCommercial)).Where(u => !enEquipe.Contains(u.Id)).OrderBy(u => u.Nom)
                .Select(u => new { id = u.Id, nom = u.Nom }).ToList();
            var usagesService = await UsagesServices(db);
            var usagesConcurrent = await db.Affaires.Where(a => a.ConcurrentId != null).GroupBy(a => a.ConcurrentId!.Value).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            return Results.Ok(new
            {
                modifiable = user.Peut(Droits.ComParametres, Droits.Modification),
                regions = (await db.Regions.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Nom).ToListAsync())
                    .Select(r => new { id = r.Id, nom = r.Nom, ordre = r.Ordre, actif = r.Actif, usages = usagesRegion.GetValueOrDefault(r.Id) }),
                equipe = new
                {
                    membres = membres.Select(m => new { userId = m.UserId, nom = m.Nom, regionId = m.RegionId, initiales = m.Initiales, dansStatistiques = m.DansStatistiques }),
                    disponibles,
                },
                listes = await Listes(db, true),
                services = (await db.Services.AsNoTracking().OrderBy(s => s.Ordre).ToListAsync())
                    .Select(s => new { id = s.Id, code = s.Code, libelle = s.Libelle, ordre = s.Ordre, actif = s.Actif, fonctions = s.Fonctions, usages = usagesService.GetValueOrDefault(s.Code) }),
                concurrents = (await db.Concurrents.AsNoTracking().OrderBy(c => c.Nom).ToListAsync())
                    .Select(c => new { id = c.Id, nom = c.Nom, ville = c.Ville, usages = usagesConcurrent.GetValueOrDefault(c.Id) }),
                delais = await Delais(db),
                fonctions = (await users.FonctionsAsync()).Select(f => new { code = f.Code, label = f.Label }),
                // Choix proposés pour rattacher un produit d'intérêt à une activité de PROGIX ou à une catégorie d'articles du négoce.
                activites = (await projets.ActivitesAsync()).Select(a => new { code = a.Code, libelle = a.Libelle, actif = a.Actif }),
                categories = (await Categories(categories)).Select(c => new { id = c.Id, libelle = c.Libelle, actif = c.Actif }),
            });
        });

        // ---------- Régions commerciales (décision D10)

        ecrire.MapPost("/regions", async (NomRegion corps, CommercialDbContext db) =>
        {
            var nom = (corps.Nom ?? "").Trim();
            if (Erreur(nom, "nom", "Le nom de la région", 100) is { } e) return e;
            if (await NomRegionPris(db, nom, null)) return Conflit($"La région « {nom} » existe déjà.");
            var ordre = await db.Regions.AnyAsync() ? await db.Regions.MaxAsync(r => r.Ordre) + 1 : 1;
            var r = new RegionCommerciale { Nom = nom, Ordre = ordre, Actif = corps.Actif ?? true };
            db.Regions.Add(r);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = r.Id, nom = r.Nom, ordre = r.Ordre, actif = r.Actif, usages = 0 });
        });

        ecrire.MapPut("/regions/ordre", async (Ordre corps, CommercialDbContext db) =>
        {
            var liste = await db.Regions.ToListAsync();
            Reordonner(liste, corps.Ids, r => r.Id, (r, i) => r.Ordre = i);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapPut("/regions/{id:guid}", async (Guid id, NomRegion corps, CommercialDbContext db) =>
        {
            var r = await db.Regions.FindAsync(id);
            if (r is null) return Results.NotFound();
            var nom = (corps.Nom ?? r.Nom).Trim();
            if (Erreur(nom, "nom", "Le nom de la région", 100) is { } e) return e;
            if (await NomRegionPris(db, nom, id)) return Conflit($"La région « {nom} » existe déjà.");
            r.Nom = nom;
            r.Actif = corps.Actif ?? r.Actif;
            r.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapDelete("/regions/{id:guid}", async (Guid id, CommercialDbContext db) =>
        {
            var r = await db.Regions.FindAsync(id);
            if (r is null) return Results.NotFound();
            if ((await UsagesRegions(db)).GetValueOrDefault(id) > 0)
                return Conflit($"La région « {r.Nom} » est utilisée (équipe, clients ou prévisions de chiffre d'affaires) : désactivez-la plutôt que de la supprimer.");
            db.Regions.Remove(r);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Équipe commerciale (décision D20) : région, initiales et présence dans les statistiques

        ecrire.MapPut("/equipe/{userId:guid}", async (Guid userId, ReglageMembre corps, CommercialDbContext db, IUtilisateursLookup users) =>
        {
            var initiales = (corps.Initiales ?? "").Trim().ToUpperInvariant();
            if (initiales.Length > 3) return Invalide("initiales", "Trois lettres maximum.");
            if (corps.RegionId is { } rid && !await db.Regions.AnyAsync(r => r.Id == rid)) return Invalide("regionId", "Cette région n'existe pas.");
            var m = await db.Equipe.FirstOrDefaultAsync(x => x.UserId == userId);
            if (m is null)
            {
                var personne = (await users.ParQualiteAsync(Droits.QualiteCommercial)).FirstOrDefault(u => u.Id == userId);
                if (personne is null) return Conflit("Cette personne n'a pas de fonction commerciale : elle ne peut pas rejoindre l'équipe.");
                m = new MembreEquipe { UserId = userId, Nom = personne.Nom };
                db.Equipe.Add(m);
            }
            m.RegionId = corps.RegionId;
            m.Initiales = initiales.Length == 0 ? null : initiales;
            m.DansStatistiques = corps.DansStatistiques ?? m.DansStatistiques;
            m.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { userId = m.UserId, nom = m.Nom, regionId = m.RegionId, initiales = m.Initiales, dansStatistiques = m.DansStatistiques });
        });

        ecrire.MapDelete("/equipe/{userId:guid}", async (Guid userId, CommercialDbContext db) =>
        {
            var n = await db.Equipe.Where(m => m.UserId == userId).ExecuteDeleteAsync();
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });

        // ---------- Listes paramétrables : le code se fixe à la création et ne change plus (il est gardé par les fiches, affaires et réclamations)

        ecrire.MapPost("/listes/{type}", async (string type, SaisieValeur corps, CommercialDbContext db, IProjetsLookup projets, IEnumerable<ICategoriesArticlesLookup> categories) =>
        {
            if (!TypesDeListe.Contains(type)) return Results.NotFound();
            var libelle = (corps.Libelle ?? "").Trim();
            if (Erreur(libelle, "libelle", "Le libellé", 150) is { } e) return e;
            if (type == TypesListe.Produit && await RattachementInvalide(corps, projets, categories) is { } r) return r;
            if (await LibellePris(db, type, libelle, null)) return Conflit($"« {libelle} » existe déjà dans cette liste.");
            var codes = await db.Listes.Where(l => l.Type == type).Select(l => l.Code).ToListAsync();
            var ordre = await db.Listes.Where(l => l.Type == type).AnyAsync() ? await db.Listes.Where(l => l.Type == type).MaxAsync(l => l.Ordre) + 1 : 1;
            var v = new ValeurListe
            {
                Type = type, Code = CodeUnique(libelle, codes), Libelle = libelle, Ordre = ordre, Actif = corps.Actif ?? true,
                Activite = type == TypesListe.Produit ? Nettoyer(corps.Activite, 60) : null,
                CategorieArticleId = type == TypesListe.Produit ? corps.CategorieArticleId : null,
            };
            db.Listes.Add(v);
            await db.SaveChangesAsync();
            return Results.Ok(Valeur(v, 0));
        });

        ecrire.MapPut("/listes/{type}/ordre", async (string type, Ordre corps, CommercialDbContext db) =>
        {
            if (!TypesDeListe.Contains(type)) return Results.NotFound();
            var liste = await db.Listes.Where(l => l.Type == type).ToListAsync();
            Reordonner(liste, corps.Ids, l => l.Id, (l, i) => l.Ordre = i);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapPut("/listes/{type}/{id:guid}", async (string type, Guid id, SaisieValeur corps, CommercialDbContext db, IProjetsLookup projets, IEnumerable<ICategoriesArticlesLookup> categories) =>
        {
            if (!TypesDeListe.Contains(type)) return Results.NotFound();
            var v = await db.Listes.FirstOrDefaultAsync(l => l.Id == id && l.Type == type);
            if (v is null) return Results.NotFound();
            var libelle = (corps.Libelle ?? v.Libelle).Trim();
            if (Erreur(libelle, "libelle", "Le libellé", 150) is { } e) return e;
            // Un rattachement déjà en place reste accepté même si l'activité ou la catégorie a été désactivée depuis.
            if (type == TypesListe.Produit && (Nettoyer(corps.Activite, 60) != v.Activite || corps.CategorieArticleId != v.CategorieArticleId)
                && await RattachementInvalide(corps, projets, categories) is { } r) return r;
            if (await LibellePris(db, type, libelle, id)) return Conflit($"« {libelle} » existe déjà dans cette liste.");
            var actif = corps.Actif ?? v.Actif;
            if (v.Actif && !actif && !await db.Listes.AnyAsync(l => l.Type == type && l.Id != id && l.Actif))
                return Conflit("Une liste garde au moins une valeur active : les formulaires n'auraient plus rien à proposer.");
            v.Libelle = libelle;
            v.Actif = actif;
            if (type == TypesListe.Produit)
            {
                v.Activite = Nettoyer(corps.Activite, 60);
                v.CategorieArticleId = corps.CategorieArticleId;
            }
            v.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapDelete("/listes/{type}/{id:guid}", async (string type, Guid id, CommercialDbContext db) =>
        {
            if (!TypesDeListe.Contains(type)) return Results.NotFound();
            var v = await db.Listes.FirstOrDefaultAsync(l => l.Id == id && l.Type == type);
            if (v is null) return Results.NotFound();
            if ((await UsagesListe(db, type)).GetValueOrDefault(v.Code) > 0)
                return Conflit($"« {v.Libelle} » est déjà utilisé (fiches, affaires ou réclamations) : décochez « Proposé » plutôt que de le supprimer.");
            if (v.Actif && !await db.Listes.AnyAsync(l => l.Type == type && l.Id != id && l.Actif))
                return Conflit("Une liste garde au moins une valeur active : les formulaires n'auraient plus rien à proposer.");
            db.Listes.Remove(v);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Services des réclamations et fonctions qui en fournissent le responsable (décision D17)

        ecrire.MapPost("/services", async (SaisieService corps, CommercialDbContext db, IUtilisateursLookup users) =>
        {
            var libelle = (corps.Libelle ?? "").Trim();
            if (Erreur(libelle, "libelle", "Le libellé du service", 150) is { } e) return e;
            if (await db.Services.AnyAsync(s => s.Libelle.ToLower() == libelle.ToLower())) return Conflit($"Le service « {libelle} » existe déjà.");
            if (await ControleFonctions(corps.Fonctions, users) is { } refus) return refus;
            var codes = await db.Services.Select(s => s.Code).ToListAsync();
            var ordre = await db.Services.AnyAsync() ? await db.Services.MaxAsync(s => s.Ordre) + 1 : 1;
            var s = new ServiceReclamation { Code = CodeUnique(libelle, codes), Libelle = libelle, Ordre = ordre, Actif = corps.Actif ?? true, Fonctions = Distinctes(corps.Fonctions) };
            db.Services.Add(s);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = s.Id, code = s.Code, libelle = s.Libelle, ordre = s.Ordre, actif = s.Actif, fonctions = s.Fonctions, usages = 0 });
        });

        ecrire.MapPut("/services/ordre", async (Ordre corps, CommercialDbContext db) =>
        {
            var liste = await db.Services.ToListAsync();
            Reordonner(liste, corps.Ids, s => s.Id, (s, i) => s.Ordre = i);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapPut("/services/{id:guid}", async (Guid id, SaisieService corps, CommercialDbContext db, IUtilisateursLookup users) =>
        {
            var s = await db.Services.FindAsync(id);
            if (s is null) return Results.NotFound();
            var libelle = (corps.Libelle ?? s.Libelle).Trim();
            if (Erreur(libelle, "libelle", "Le libellé du service", 150) is { } e) return e;
            if (await db.Services.AnyAsync(x => x.Id != id && x.Libelle.ToLower() == libelle.ToLower())) return Conflit($"Le service « {libelle} » existe déjà.");
            var fonctions = corps.Fonctions ?? s.Fonctions;
            // Les fonctions déjà rattachées restent acceptées même si la fonction a été supprimée depuis : seules les nouvelles sont contrôlées.
            if (await ControleFonctions(fonctions.Except(s.Fonctions).ToList(), users, vide: false) is { } refus) return refus;
            if (fonctions.Count == 0) return Invalide("fonctions", "Un service est rattaché à au moins une fonction : le responsable se choisit parmi ses membres.");
            s.Libelle = libelle;
            s.Actif = corps.Actif ?? s.Actif;
            s.Fonctions = Distinctes(fonctions);
            s.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapDelete("/services/{id:guid}", async (Guid id, CommercialDbContext db) =>
        {
            var s = await db.Services.FindAsync(id);
            if (s is null) return Results.NotFound();
            if ((await UsagesServices(db)).GetValueOrDefault(s.Code) > 0)
                return Conflit($"Le service « {s.Libelle} » porte des réclamations : décochez « Proposé » plutôt que de le supprimer.");
            db.Services.Remove(s);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Concurrents (créés ici ou à la volée à la clôture d'une affaire ratée)

        ecrire.MapPost("/concurrents", async (SaisieConcurrent corps, CommercialDbContext db) =>
        {
            var nom = (corps.Nom ?? "").Trim();
            if (Erreur(nom, "nom", "Le nom du concurrent", 150) is { } e) return e;
            if (await db.Concurrents.AnyAsync(c => c.Nom.ToLower() == nom.ToLower())) return Conflit($"Le concurrent « {nom} » existe déjà.");
            var c = new Concurrent { Nom = nom, Ville = Nettoyer(corps.Ville, 100) };
            db.Concurrents.Add(c);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = c.Id, nom = c.Nom, ville = c.Ville, usages = 0 });
        });

        ecrire.MapPut("/concurrents/{id:guid}", async (Guid id, SaisieConcurrent corps, CommercialDbContext db) =>
        {
            var c = await db.Concurrents.FindAsync(id);
            if (c is null) return Results.NotFound();
            var nom = (corps.Nom ?? c.Nom).Trim();
            if (Erreur(nom, "nom", "Le nom du concurrent", 150) is { } e) return e;
            if (await db.Concurrents.AnyAsync(x => x.Id != id && x.Nom.ToLower() == nom.ToLower())) return Conflit($"Le concurrent « {nom} » existe déjà.");
            c.Nom = nom;
            c.Ville = Nettoyer(corps.Ville, 100);
            c.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        ecrire.MapDelete("/concurrents/{id:guid}", async (Guid id, CommercialDbContext db) =>
        {
            var c = await db.Concurrents.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (await db.Affaires.AnyAsync(a => a.ConcurrentId == id))
                return Conflit($"Le concurrent « {c.Nom} » figure sur des affaires perdues : il ne peut pas être supprimé.");
            db.Concurrents.Remove(c);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Délais (décision D11) : réclamations, vérification, alerte des actions, conservation des avis

        ecrire.MapPut("/delais", async (SaisieDelais corps, CommercialDbContext db) =>
        {
            var erreurs = new Dictionary<string, string[]>();
            void Borne(int? v, string champ, string libelle, int max)
            {
                if (v is null || v < 1 || v > max) erreurs[champ] = [$"{libelle} : un nombre entier entre 1 et {max}."];
            }
            Borne(corps.HeuresH24, "heuresH24", "Délai de 24 h (en heures)", MaxHeures);
            Borne(corps.HeuresH48, "heuresH48", "Délai de 48 h (en heures)", MaxHeures);
            Borne(corps.HeuresPlus48h, "heuresPlus48h", "Délai « plus de 48 h » (en heures)", MaxHeures);
            Borne(corps.JoursVerification, "joursVerification", "Vérification de l'efficacité (en jours)", MaxJours);
            Borne(corps.JoursActions, "joursActions", "Alerte des actions à venir (en jours)", MaxJours);
            Borne(corps.MoisConservationAvis, "moisConservationAvis", "Conservation des avis (en mois)", MaxMois);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            var valeurs = new Dictionary<string, int>
            {
                [ClesParametre.HeuresH24] = corps.HeuresH24!.Value, [ClesParametre.HeuresH48] = corps.HeuresH48!.Value, [ClesParametre.HeuresPlus48h] = corps.HeuresPlus48h!.Value,
                [ClesParametre.JoursVerification] = corps.JoursVerification!.Value, [ClesParametre.JoursActions] = corps.JoursActions!.Value, [ClesParametre.MoisAvis] = corps.MoisConservationAvis!.Value,
            };
            var existants = await db.Parametres.Where(p => valeurs.Keys.Contains(p.Cle)).ToListAsync();
            foreach (var (cle, v) in valeurs)
            {
                var p = existants.FirstOrDefault(x => x.Cle == cle);
                if (p is null) db.Parametres.Add(new ParametreCommercial { Cle = cle, Valeur = v.ToString(CultureInfo.InvariantCulture) });
                else p.Valeur = v.ToString(CultureInfo.InvariantCulture);
            }
            await db.SaveChangesAsync();
            return Results.Ok(await Delais(db));
        });
    }

    // ---------- Lectures partagées

    private static async Task<object> Delais(CommercialDbContext db)
    {
        var p = await db.Parametres.AsNoTracking().ToDictionaryAsync(x => x.Cle, x => x.Valeur);
        int Lire(string cle) => p.TryGetValue(cle, out var v) && int.TryParse(v, CultureInfo.InvariantCulture, out var n) ? n
            : int.Parse(DonneesDeDepart.Parametres[cle], CultureInfo.InvariantCulture);
        return new
        {
            heuresH24 = Lire(ClesParametre.HeuresH24), heuresH48 = Lire(ClesParametre.HeuresH48), heuresPlus48h = Lire(ClesParametre.HeuresPlus48h),
            joursVerification = Lire(ClesParametre.JoursVerification), joursActions = Lire(ClesParametre.JoursActions), moisConservationAvis = Lire(ClesParametre.MoisAvis),
        };
    }

    private static object Valeur(ValeurListe v, int usages) =>
        new { id = v.Id, code = v.Code, libelle = v.Libelle, ordre = v.Ordre, actif = v.Actif, activite = v.Activite, categorieArticleId = v.CategorieArticleId, usages };

    /// <summary>Les cinq listes, chacune dans son ordre ; avec le nombre d'usages de chaque valeur pour l'écran de paramétrage.</summary>
    private static async Task<Dictionary<string, object[]>> Listes(CommercialDbContext db, bool avecUsages)
    {
        var toutes = await db.Listes.AsNoTracking().OrderBy(l => l.Ordre).ThenBy(l => l.Libelle).ToListAsync();
        var resultat = new Dictionary<string, object[]>();
        foreach (var type in TypesDeListe)
        {
            var usages = avecUsages ? await UsagesListe(db, type) : [];
            resultat[type] = toutes.Where(l => l.Type == type).Select(l => Valeur(l, usages.GetValueOrDefault(l.Code))).ToArray();
        }
        return resultat;
    }

    // ---------- Usages : une valeur utilisée se désactive, elle ne se supprime pas

    private static async Task<Dictionary<Guid, int>> UsagesRegions(CommercialDbContext db)
    {
        var total = new Dictionary<Guid, int>();
        void Ajouter(IEnumerable<Guid> ids) { foreach (var id in ids) total[id] = total.GetValueOrDefault(id) + 1; }
        Ajouter(await db.Equipe.Where(m => m.RegionId != null).Select(m => m.RegionId!.Value).ToListAsync());
        Ajouter(await db.Conditions.Where(c => c.RegionId != null).Select(c => c.RegionId!.Value).ToListAsync());
        Ajouter(await db.CaPrevus.Select(c => c.RegionId).ToListAsync());
        return total;
    }

    private static async Task<Dictionary<string, int>> UsagesServices(CommercialDbContext db) =>
        await db.Reclamations.Where(r => r.ServiceCode != null).GroupBy(r => r.ServiceCode!).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);

    private static async Task<Dictionary<string, int>> UsagesListe(CommercialDbContext db, string type)
    {
        var total = new Dictionary<string, int>();
        void Ajouter(IEnumerable<string?> codes) { foreach (var c in codes) if (c is not null) total[c] = total.GetValueOrDefault(c) + 1; }
        switch (type)
        {
            case TypesListe.Source:
                Ajouter(await db.Fiches.Select(f => (string?)f.Source).ToListAsync());
                Ajouter(await db.Affaires.Select(a => (string?)a.Source).ToListAsync());
                break;
            case TypesListe.Segment:
                Ajouter(await db.Fiches.Select(f => f.Segment).ToListAsync());
                break;
            case TypesListe.Produit:
                Ajouter((await db.Fiches.Select(f => f.ProduitsInteret).ToListAsync()).SelectMany(x => x).Cast<string?>());
                Ajouter((await db.Affaires.Select(a => a.Produits).ToListAsync()).SelectMany(x => x).Cast<string?>());
                break;
            case TypesListe.MotifPerte:
                Ajouter(await db.Affaires.Select(a => a.MotifPerte).ToListAsync());
                break;
            case TypesListe.NatureService:
                Ajouter((await db.Reclamations.Select(r => r.NatureServices).ToListAsync()).SelectMany(x => x).Cast<string?>());
                break;
        }
        return total;
    }

    // ---------- Contrôles

    private static async Task<bool> NomRegionPris(CommercialDbContext db, string nom, Guid? sauf) =>
        await db.Regions.AnyAsync(r => r.Id != sauf && r.Nom.ToLower() == nom.ToLower());

    private static async Task<bool> LibellePris(CommercialDbContext db, string type, string libelle, Guid? sauf) =>
        await db.Listes.AnyAsync(l => l.Type == type && l.Id != sauf && l.Libelle.ToLower() == libelle.ToLower());

    /// <summary>Les fonctions d'un service existent et il en faut au moins une (le responsable se choisit parmi elles).</summary>
    private static async Task<IResult?> ControleFonctions(List<string>? fonctions, IUtilisateursLookup users, bool vide = true)
    {
        if (vide && (fonctions is null || fonctions.Count == 0))
            return Invalide("fonctions", "Un service est rattaché à au moins une fonction : le responsable se choisit parmi ses membres.");
        var connues = (await users.FonctionsAsync()).Select(f => f.Code).ToHashSet();
        var inconnue = fonctions?.FirstOrDefault(f => !connues.Contains(f));
        return inconnue is null ? null : Invalide("fonctions", $"La fonction « {inconnue} » n'existe pas.");
    }

    private static List<string> Distinctes(IEnumerable<string>? fonctions) => [.. (fonctions ?? []).Select(f => f.Trim()).Where(f => f.Length > 0).Distinct()];

    /// <summary>Catégories d'articles du négoce, vides si le module n'est pas là.</summary>
    private static async Task<IReadOnlyList<CategorieArticleResume>> Categories(IEnumerable<ICategoriesArticlesLookup> categories) =>
        categories.FirstOrDefault() is { } c ? await c.CategoriesAsync() : [];

    /// <summary>
    /// Produit d'intérêt : l'activité doit être le code d'une activité de PROGIX active, la catégorie une catégorie d'articles active du négoce
    /// (contrats <see cref="IProjetsLookup.ActivitesAsync"/> et <see cref="ICategoriesArticlesLookup"/>). Vides : aucun rattachement.
    /// </summary>
    private static async Task<IResult?> RattachementInvalide(SaisieValeur corps, IProjetsLookup projets, IEnumerable<ICategoriesArticlesLookup> categories)
    {
        var erreurs = new Dictionary<string, string[]>();
        if (Nettoyer(corps.Activite, 60) is { } activite && !(await projets.ActivitesAsync()).Any(a => a.Actif && a.Code == activite))
            erreurs["activite"] = ["Choisissez une activité de PROGIX proposée (Paramétrage, « Activités et étapes »)."];
        if (corps.CategorieArticleId is Guid categorie && !(await Categories(categories)).Any(c => c.Actif && c.Id == categorie))
            erreurs["categorieArticleId"] = ["Choisissez une catégorie d'articles proposée."];
        return erreurs.Count > 0 ? Results.ValidationProblem(erreurs) : null;
    }

    private static IResult? Erreur(string valeur, string champ, string libelle, int max) =>
        valeur.Length == 0 ? Invalide(champ, $"{libelle} est obligatoire.")
        : valeur.Length > max ? Invalide(champ, $"{libelle} : {max} caractères au maximum.") : null;

    private static IResult Invalide(string champ, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [champ] = [message] });

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    private static string? Nettoyer(string? v, int max)
    {
        var t = (v ?? "").Trim();
        return t.Length == 0 ? null : t.Length > max ? t[..max] : t;
    }

    /// <summary>Applique l'ordre demandé (rang 1, 2, 3...) ; les éléments non cités suivent, dans leur ordre actuel.</summary>
    private static void Reordonner<T>(List<T> elements, List<Guid>? ids, Func<T, Guid> id, Action<T, int> fixer)
    {
        var demande = ids ?? [];
        var rang = demande.Select((x, i) => (x, i)).GroupBy(p => p.x).ToDictionary(g => g.Key, g => g.First().i);
        var tries = elements.OrderBy(e => rang.TryGetValue(id(e), out var r) ? r : int.MaxValue).ToList();
        for (var i = 0; i < tries.Count; i++) fixer(tries[i], i + 1);
    }

    /// <summary>Code stable d'une valeur : le libellé sans accents ni ponctuation, en minuscules, unique dans sa liste.</summary>
    public static string CodeUnique(string libelle, IEnumerable<string> existants)
    {
        var sb = new StringBuilder();
        foreach (var c in libelle.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
        }
        var base_ = string.Join('_', sb.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (base_.Length == 0) base_ = "valeur";
        if (base_.Length > 50) base_ = base_[..50].TrimEnd('_');
        var pris = existants.ToHashSet();
        var code = base_;
        for (var n = 2; pris.Contains(code); n++) code = $"{base_}_{n}";
        return code;
    }
}
