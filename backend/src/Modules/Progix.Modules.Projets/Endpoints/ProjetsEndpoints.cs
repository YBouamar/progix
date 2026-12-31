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

public static class ProjetsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets").WithTags("Projets").RequireAuthorization();

        g.MapGet("/referentiel", async (ProjetsDbContext db, IUtilisateursLookup users) => Results.Ok(new
        {
            entites = Entites.Labels.Select(e => new { code = e.Key, label = e.Value }),
            // Types proposés, dans l'ordre du Paramétrage ; un type désactivé reste affiché sur les projets qui le portent.
            types = (await db.TypesConstruction.AsNoTracking().OrderBy(t => t.Ordre).ToListAsync()).Select(t => new { code = t.Code, label = t.Libelle, actif = t.Actif }),
            typesOuvrage = TypesOuvrage.Labels.Select(t => new { code = t.Key, label = t.Value }),
            statuts = StatutsProjet.Labels.Select(s => new { code = s.Key, label = s.Value }),
            commerciaux = await CommerciauxProposesAsync(users),
        }));

        g.MapGet("/filtres", async (ProjetsDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user) => Results.Ok(await FiltresProjets.ChoixAsync(db, partenaires, user)));

        g.MapGet("/", async (ProjetsDbContext db, IPartenairesLookup partenaires, [AsParameters] FiltresProjets filtres, string? statut, string? entite,
            int? annee, string? q, bool? supprimes, bool? liste, ClaimsPrincipal user, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var del = supprimes ?? false;
            var query = db.Projets.AsNoTracking().Where(p => p.Supprime == del);
            // Page « Projets » (liste=true) : chacun n'y voit que son périmètre. Les recherches ouvrent toujours tout projet.
            var plans = liste == true && PerimetreDessin.Restreint(user);
            if (liste == true) query = PerimetreProjets.Liste(db, user, query);
            if (!string.IsNullOrWhiteSpace(entite)) query = query.Where(p => p.Entite == entite);
            if (annee is int a)
                query = query.Where(p => p.DateCreation >= new DateOnly(a, 1, 1) && p.DateCreation <= new DateOnly(a, 12, 31));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                var clients = await partenaires.RechercherAsync(q);
                query = query.Where(p => EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Libelle, like) || EF.Functions.ILike(p.Ville ?? "", like) || clients.Contains(p.ClientId));
            }

            query = filtres.Appliquer(query, db);

            // Compteurs par statut, calculés avant le filtre de statut pour alimenter les onglets.
            var parStatut = await query.GroupBy(p => p.Statut).Select(x => new { Statut = x.Key, Nb = x.Count() }).ToListAsync();
            if (!string.IsNullOrWhiteSpace(statut)) query = query.Where(p => p.Statut == statut);

            var total = await query.CountAsync();
            var rows = await query.OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            var noms = await partenaires.NomsAsync(rows.Select(r => r.ClientId));
            var idsPage = rows.Select(r => r.Id).ToList();
            var dalles = await db.Dalles.Where(d => idsPage.Contains(d.ProjetId)).GroupBy(d => d.ProjetId)
                .Select(x => new { x.Key, Nb = x.Count(), Surface = x.Sum(d => d.Surface), Faites = x.Count(d => d.EtapesFaites >= Etapes.Total) }).ToDictionaryAsync(x => x.Key);
            // Ingénieurs d'exécution et d'étude, distingués dans la liste (2026-12-26).
            var ings = (await db.Affectations.AsNoTracking().Where(a => idsPage.Contains(a.ProjetId) && a.Fin == null && (a.Fonction == Fonctions.Ingenieur || a.Fonction == Fonctions.IngenieurEtude)).ToListAsync())
                .GroupBy(a => (a.ProjetId, a.Fonction)).ToDictionary(x => x.Key, x => string.Join(", ", x.Select(a => a.UserNom)));
            var items = rows.Select(p => new ProjetListItem(p.Id, p.Code, p.Libelle, noms.GetValueOrDefault(p.ClientId, ""), p.Ville, p.DateCreation,
                p.Entite, p.TypeConstruction, TypesConstruction.Libelle(p.TypeConstruction),
                p.Statut, StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut), p.Bloque, p.Supprime,
                p.Supprime ? $"Supprimé le {p.SuppressionLe:dd/MM/yyyy} par {p.SuppressionPar}. Motif : {p.SuppressionMotif}" : null,
                dalles.GetValueOrDefault(p.Id)?.Nb ?? 0, dalles.GetValueOrDefault(p.Id)?.Surface ?? 0,
                ings.GetValueOrDefault((p.Id, Fonctions.Ingenieur), ""), dalles.GetValueOrDefault(p.Id)?.Faites ?? 0, ings.GetValueOrDefault((p.Id, Fonctions.IngenieurEtude), ""), p.TypeOuvrage)).ToList();
            return Results.Ok(new
            {
                items, total, page, pageSize, limiteAuxPlans = plans, limiteAMesProjets = liste == true && PerimetreIngenieur.Restreint(user),
                compteurs = StatutsProjet.Labels.Select(s => new { statut = s.Key, label = s.Value, nb = parStatut.FirstOrDefault(x => x.Statut == s.Key)?.Nb ?? 0 }),
            });
        });

        // Avertissement de doublon sur le libellé : il n'empêche pas la création.
        g.MapGet("/doublon", async (ProjetsDbContext db, IPartenairesLookup partenaires, string libelle, Guid? sauf) =>
        {
            var l = libelle.Trim();
            var p = await db.Projets.AsNoTracking().Where(x => !x.Supprime && x.Id != sauf)
                .FirstOrDefaultAsync(x => EF.Functions.ILike(x.Libelle, l));
            if (p is null) return Results.Ok(new { doublon = false });
            var noms = await partenaires.NomsAsync([p.ClientId]);
            return Results.Ok(new
            {
                doublon = true, id = p.Id, code = p.Code, client = noms.GetValueOrDefault(p.ClientId, ""),
                statut = StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut),
            });
        });

        g.MapGet("/{id:guid}", async (Guid id, ProjetsDbContext db, IPartenairesLookup partenaires, PerimetreIngenieur perimetre, ClaimsPrincipal user) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            // La fiche d'un autre ingénieur se consulte, en lecture seule.
            return Results.Ok(await ToDetail(p, partenaires) with { PeutModifier = await perimetre.PeutModifierAsync(user, PerimetreIngenieur.Projet, id) });
        });

        g.MapPost("/", async (ProjetInput input, ProjetsDbContext db, IPartenairesLookup partenaires, IUtilisateursLookup users, EtudesProjet etudes, ClaimsPrincipal user) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var (p, erreurs) = await CreerAsync(input, db, partenaires, users, user);
            if (p is null) return Results.ValidationProblem(erreurs);
            await etudes.AffecterCreateurAsync(p, user);
            await tx.CommitAsync();
            return Results.Created($"/api/projets/{p.Id}", await ToDetail(p, partenaires));
        }).RequireAuthorization(Policies.Commercial);

        g.MapPut("/{id:guid}", async (Guid id, ProjetInput input, ProjetsDbContext db, IPartenairesLookup partenaires, IUtilisateursLookup users, IEnumerable<IVerrouTypeOuvrage> verrous, CancellationToken ct) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            var erreurs = await Valider(input, partenaires, db, p);
            var commercial = await CommercialAsync(input.CommercialId, users, erreurs, p.CommercialId, p.CommercialNom);
            // Le code porte l'entité : elle ne change plus après la création.
            if (input.DateCreation is DateOnly d && d != p.DateCreation) erreurs["dateCreation"] = ["La date de création ne peut plus être modifiée."];
            if (input.Entite != p.Entite) erreurs["entite"] = ["L'entité émettrice ne peut plus être modifiée."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            // Le prix se calcule selon le type d'ouvrage : il ne change plus une fois un prix calculé.
            if (input.TypeOuvrage is { } ouvrage && ouvrage != p.TypeOuvrage)
                foreach (var v in verrous)
                    if (await v.RefusAsync(id, ct) is { } refus)
                        return Conflit($"Le type d'ouvrage ne peut plus être changé : {refus}, et le calcul du prix dépend de ce type.");
            Appliquer(p, input, commercial);
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(Policies.Commercial);

        // Forfait propre au projet (DH/m²) : remplace la grille pour ses devis ; vide, la grille s'applique.
        // Réservé par les habilitations (module « Prix forfaitaires »). Les brouillons le reprennent à leur prochain enregistrement.
        g.MapPut("/{id:guid}/forfait", async (Guid id, ForfaitProjetInput input, ProjetsDbContext db, IPartenairesLookup partenaires) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            if (input.Forfait is < 0 or > 100000) return Conflit("Le forfait est un prix en DH/m² compris entre 0 et 100 000.");
            p.ForfaitPropre = input.Forfait is > 0 ? Math.Round(input.Forfait.Value, 2) : null;
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        });

        // Réaffectation à une autre entité : nouveau code de projet, et nouveaux numéros pour tous ses documents.
        g.MapPost("/{id:guid}/reaffecter", async (Guid id, ReaffectationInput input, ProjetsDbContext db, IPartenairesLookup partenaires,
            IProjetsLookup lookup, IEnumerable<IReaffectationEntite> modules, IEnumerable<IVerrouEntite> verrous, ClaimsPrincipal user) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            if (!Entites.Labels.ContainsKey(input.Entite)) return Conflit("Entité inconnue.");
            if (input.Entite == p.Entite) return Conflit("Le projet appartient déjà à cette entité.");
            // Un ingénieur change l'entité tant que le contrat n'est pas signé par le client et qu'aucune dalle n'a commencé son chantier.
            if (!user.IsInRole(Roles.Directeur) && !user.IsInRole(Roles.ChefProjet) && !user.IsInRole(Roles.ResponsableAdministratif)
                && await VerrouEntiteAsync(p, db, verrous) is { } refus)
                return Conflit($"L'entité de ce projet ne peut plus être changée par un ingénieur : {refus}. Demandez au directeur, au chef de projet ou au responsable administratif.");
            var ancienne = p.Entite;
            var ancienCode = p.Code;
            var annee = p.DateCreation.Year;
            p.Entite = input.Entite;
            p.Code = $"{input.Entite}-{annee}-{await db.NumeroSuivantAsync($"projet:{input.Entite}:{annee}"):00000}";
            p.UpdatedAt = DateTime.UtcNow;
            db.Remarques.Add(new Remarque
            {
                ProjetId = p.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Projet réaffecté de {ancienne} à {input.Entite}. Ancien code : {ancienCode}. Les documents du projet ont reçu de nouveaux numéros.",
            });
            await db.SaveChangesAsync();
            var resume = (await lookup.ProjetAsync(p.Id, avecDalles: true))!;
            foreach (var m in modules) await m.ReaffecterAsync(resume, ancienne, user.UserName());
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(p => p.RequireRole(Policies.RolesChangementEntite));

        // Extraction de dalles vers un nouveau projet (décidé le 2026-12-01) : dalles dont le chantier n'a pas commencé,
        // avec toutes leurs informations (suivi, études, plans, fichiers, dépenses). Le nouveau projet reprend la fiche de l'ancien,
        // dans l'entité choisie. Les devis non validés de l'ancien projet perdent ces dalles ; un devis validé garde ses lignes.
        g.MapPost("/{id:guid}/extraire", async (Guid id, ExtractionInput input, ProjetsDbContext db, IPartenairesLookup partenaires, IProjetsLookup lookup,
            IEnumerable<IUsagesDalle> usages, IEnumerable<IDeplacementDalle> deplacements, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            var entite = input.Entite?.Trim() ?? "";
            var libelle = input.Libelle?.Trim() ?? "";
            var ids = (input.Dalles ?? []).Distinct().ToList();
            var e = new Dictionary<string, string[]>();
            if (ids.Count == 0) e["dalles"] = ["Choisissez au moins une dalle."];
            if (!Entites.Labels.ContainsKey(entite)) e["entite"] = ["Entité inconnue."];
            if (libelle.Length is < 2 or > 200) e["libelle"] = ["Le libellé du nouveau projet compte entre 2 et 200 caractères."];
            if (e.Count > 0) return Results.ValidationProblem(e);
            var dalles = await db.Dalles.Where(d => d.ProjetId == id && ids.Contains(d.Id)).OrderBy(d => d.Numero).ToListAsync(ct);
            if (dalles.Count != ids.Count) return Conflit("Une des dalles choisies n'appartient pas à ce projet.");
            if (dalles.FirstOrDefault(d => d.EtapesFaites >= Etapes.ReceptionCoffrage) is { } commencee)
                return Conflit($"La dalle {commencee.Citer(p.Code)} a commencé son chantier (réception du coffrage) : elle reste dans ce projet.");

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var date = HeureMaroc.Aujourdhui;
            var n = new Projet
            {
                Code = $"{entite}-{date.Year}-{await db.NumeroSuivantAsync($"projet:{entite}:{date.Year}", ct):00000}",
                Entite = entite, DateCreation = date, CreePar = user.UserName(), CreeParId = user.UserId(), Libelle = libelle,
                ClientId = p.ClientId, ProprietaireId = p.ProprietaireId, ProprietaireLibre = p.ProprietaireLibre, Adresse = p.Adresse, Ville = p.Ville,
                TypeConstruction = p.TypeConstruction, Description = p.Description, CommercialId = p.CommercialId, CommercialNom = p.CommercialNom,
                CommercialRepris = p.CommercialRepris, ForfaitPropre = p.ForfaitPropre, TypeOuvrage = p.TypeOuvrage,
            };
            db.Projets.Add(n);
            await db.SaveChangesAsync(ct);
            var anciennes = new List<string>();
            foreach (var d in dalles)
            {
                anciennes.Add($"{p.Code}-{d.Numero:00}{d.Version}");
                d.ProjetId = n.Id;
                d.Numero = await db.NumeroSuivantAsync($"dalle:{n.Id:N}", ct);
            }
            // L'étude suit les dalles (2026-12-26) : même ingénieur, même date de livraison.
            (n.DateEtude, n.DateEtudeFixeeLe, n.DateEtudeFixeePar, n.DateEtudePhase) = (p.DateEtude, p.DateEtudeFixeeLe, p.DateEtudeFixeePar, p.DateEtudePhase);
            if (await db.Affectations.AsNoTracking().FirstOrDefaultAsync(a => a.ProjetId == id && a.Fonction == Fonctions.IngenieurEtude && a.Fin == null, ct) is { } etude)
                db.Affectations.Add(new Affectation { ProjetId = n.Id, Fonction = etude.Fonction, UserId = etude.UserId, UserNom = etude.UserNom, Debut = HeureMaroc.Aujourdhui, AffectePar = user.UserName() });
            var liste = string.Join(", ", anciennes);
            db.Remarques.Add(new Remarque { ProjetId = p.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"{(dalles.Count > 1 ? "Dalles extraites" : "Dalle extraite")} vers le nouveau projet {n.Code} : {liste}." });
            db.Remarques.Add(new Remarque { ProjetId = n.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Projet créé par extraction depuis {p.Code} ({p.Libelle}). Anciennes références : {liste}." });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            // Les autres modules suivent : devis non validés de l'ancien projet, dépenses de la dalle.
            var resume = (await lookup.ProjetAsync(n.Id, avecDalles: true))!;
            foreach (var d in dalles)
            {
                foreach (var u in usages) await u.RetirerAsync(d.Id, user.UserName(), ct);
                foreach (var m in deplacements) await m.DeplacerAsync(d.Id, resume, user.UserName(), ct);
            }
            return Results.Ok(new { id = n.Id, code = n.Code });
        }).RequireAuthorization(p => p.RequireRole(Policies.RolesChangementEntite));

        g.MapPost("/{id:guid}/bloquer", async (Guid id, MotifInput input, ProjetsDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return MotifRequis();
            p.Bloque = true;
            p.BlocageMotif = input.Motif.Trim();
            p.BlocagePar = user.UserName();
            p.BlocageLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(p => p.RequireRole(Roles.Directeur)); // le blocage est propre au directeur

        g.MapPost("/{id:guid}/debloquer", async (Guid id, ProjetsDbContext db, IPartenairesLookup partenaires) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            p.Bloque = false;
            p.BlocageMotif = p.BlocagePar = null;
            p.BlocageLe = null;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(p => p.RequireRole(Roles.Directeur));

        g.MapPost("/{id:guid}/supprimer", async (Guid id, MotifInput input, ProjetsDbContext db, IPartenairesLookup partenaires, IEnumerable<IUsagesProjet> usages, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Ce projet est déjà supprimé.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return MotifRequis();
            // Un ingénieur ne supprime qu'un projet pas encore avancé ; la direction supprime sans condition.
            if (!user.AUnRole(Policies.RolesDirection))
            {
                if (await EngagementAsync(id, db, usages, ct) is { } motif)
                    return Conflit($"Ce projet ne peut pas être supprimé par un ingénieur : {motif}. Demandez au directeur ou au chef de projet.");
            }
            p.Supprime = true;
            p.SuppressionMotif = input.Motif.Trim();
            p.SuppressionPar = user.UserName();
            p.SuppressionLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(p => p.RequireRole(Policies.RolesSuppressionProjet));

        g.MapPost("/{id:guid}/restaurer", async (Guid id, ProjetsDbContext db, IPartenairesLookup partenaires) =>
        {
            var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var fiches = await db.ProjetPartenaires.Where(x => x.ProjetId == id).Select(x => x.PartenaireId).ToListAsync();
            fiches.Add(p.ClientId);
            if (p.ProprietaireId is { } proprietaire) fiches.Add(proprietaire);
            if (await partenaires.SupprimesAsync(fiches) is { Count: > 0 } supprimees)
                return Conflit($"Ce projet utilise une fiche supprimée ({string.Join(", ", (await partenaires.NomsAsync(supprimees)).Values.Order())}) : restaurez-la d'abord, dans Clients et partenaires.");
            p.Supprime = false;
            p.SuppressionMotif = p.SuppressionPar = null;
            p.SuppressionLe = null;
            await db.SaveChangesAsync();
            return Results.Ok(await ToDetail(p, partenaires));
        }).RequireAuthorization(Policies.Direction);
    }

    /// <summary>Crée un projet, numéroté, dans la transaction ouverte par l'appelant ; sinon les erreurs de saisie, sans rien créer. Sert aussi au planning des demandes.</summary>
    internal static async Task<(Projet? Projet, Dictionary<string, string[]> Erreurs)> CreerAsync(ProjetInput input, ProjetsDbContext db, IPartenairesLookup partenaires, IUtilisateursLookup users, ClaimsPrincipal user)
    {
        var erreurs = await Valider(input, partenaires, db, null);
        var commercial = await CommercialAsync(input.CommercialId, users, erreurs, null, null);
        if (erreurs.Count > 0) return (null, erreurs);
        var date = input.DateCreation ?? HeureMaroc.Aujourdhui;
        var annee = date.Year;
        var numero = await db.NumeroSuivantAsync($"projet:{input.Entite}:{annee}");
        var p = new Projet { Code = $"{input.Entite}-{annee}-{numero:00000}", Entite = input.Entite, DateCreation = date, CreePar = user.UserName(), CreeParId = user.UserId() };
        Appliquer(p, input, commercial);
        db.Projets.Add(p);
        await db.SaveChangesAsync();
        return (p, erreurs);
    }

    internal static IResult Conflit(string message) => Results.Conflict(new { message });

    /// <summary>Ce qui empêche un ingénieur de changer l'entité : une dalle dont le chantier a commencé (réception du coffrage faite), ou un contrat signé par le client.</summary>
    internal static async Task<string?> VerrouEntiteAsync(Projet projet, ProjetsDbContext db, IEnumerable<IVerrouEntite> verrous, CancellationToken ct = default)
    {
        if (await db.Dalles.Where(d => d.ProjetId == projet.Id && d.EtapesFaites >= Etapes.ReceptionCoffrage).OrderBy(d => d.Numero).FirstOrDefaultAsync(ct) is { } dalle)
            return $"le chantier de la dalle {dalle.Citer(projet.Code)} a commencé";
        foreach (var v in verrous)
            if (await v.RefusAsync(projet.Id, ct) is { } refus) return refus;
        return null;
    }

    /// <summary>Ce qui montre qu'un projet a avancé (étape de chantier faite, devis envoyé, contrat, livraison, facture, paiement), ou null.</summary>
    internal static async Task<string?> EngagementAsync(Guid projetId, ProjetsDbContext db, IEnumerable<IUsagesProjet> usages, CancellationToken ct)
    {
        var dalles = db.Dalles.Where(d => d.ProjetId == projetId).Select(d => d.Id);
        if (await db.Etapes.AnyAsync(e => dalles.Contains(e.DalleId) && e.FaitLe != null, ct)) return "une étape du chantier est faite";
        foreach (var u in usages)
            if (await u.UsageAsync(projetId, ct) is { } motif) return motif;
        return null;
    }

    internal static IResult MotifRequis() =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["Le motif est obligatoire."] });

    /// <summary>
    /// Fonctions qui peuvent être le commercial d'un projet ou d'une demande (étendu le 2026-12-29) : les agents commerciaux, les ingénieurs,
    /// l'ingénieur en chef, le chef de projet et le directeur. Être choisi ne change ni la fonction ni les droits de la personne.
    /// </summary>
    internal static readonly string[] RolesCommerciaux = [Roles.AgentCommercial, Roles.Ingenieur, Roles.IngenieurChef, Roles.ChefProjet, Roles.Directeur];

    /// <summary>Commerciaux proposés, comptes actifs seulement : les agents commerciaux d'abord, puis les autres fonctions, par nom.</summary>
    internal static async Task<IEnumerable<object>> CommerciauxProposesAsync(IUtilisateursLookup users) =>
        (await users.ParRolesAsync(RolesCommerciaux)).OrderBy(u => u.Role == Roles.AgentCommercial ? 0 : 1).ThenBy(u => u.Nom).DistinctBy(u => u.Id)
            .Select(u => new { id = u.Id, nom = u.Nom, agent = u.Role == Roles.AgentCommercial, fonction = Roles.Find(u.Role)?.Label ?? "" });

    /// <summary>Commercial choisi, vérifié parmi les comptes actifs des fonctions permises ; null si aucun n'est choisi. Un commercial inchangé reste accepté, même devenu inactif.</summary>
    internal static async Task<UtilisateurFiche?> CommercialAsync(Guid? choisi, IUtilisateursLookup users, Dictionary<string, string[]> erreurs, Guid? actuelId, string? actuelNom)
    {
        if (choisi is not Guid cid) return null;
        if (actuelId == cid) return new UtilisateurFiche(cid, actuelNom ?? "", Roles.AgentCommercial);
        var c = (await users.ParRolesAsync(RolesCommerciaux)).FirstOrDefault(u => u.Id == cid);
        if (c is null) erreurs["commercialId"] = ["Commercial introuvable ou inactif."];
        return c;
    }

    /// <param name="actuel">Projet modifié : son type, son client et son propriétaire restent acceptés, même s'ils ne sont plus proposés.</param>
    private static async Task<Dictionary<string, string[]>> Valider(ProjetInput i, IPartenairesLookup partenaires, ProjetsDbContext db, Projet? actuel)
    {
        var e = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(i.Libelle)) e["libelle"] = ["Le libellé est obligatoire."];
        if (i.Entite is null || !Entites.Labels.ContainsKey(i.Entite)) e["entite"] = ["Entité inconnue."];
        if (i.TypeConstruction != actuel?.TypeConstruction && !await db.TypesConstruction.AnyAsync(t => t.Code == i.TypeConstruction && t.Actif)) e["typeConstruction"] = ["Type de construction inconnu ou plus proposé."];
        if (i.TypeOuvrage is not null && !TypesOuvrage.Labels.ContainsKey(i.TypeOuvrage)) e["typeOuvrage"] = ["Type d'ouvrage inconnu."];
        if (i.DateCreation is DateOnly dc && dc > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))) e["dateCreation"] = ["La date de création ne peut pas être dans le futur."];
        var ids = new List<Guid> { i.ClientId };
        if (i.ProprietaireId is Guid pid) ids.Add(pid);
        var noms = await partenaires.NomsAsync(ids);
        if (i.ClientId == Guid.Empty || !noms.ContainsKey(i.ClientId)) e["clientId"] = ["Le client est obligatoire."];
        if (i.ProprietaireId is Guid p2 && !noms.ContainsKey(p2)) e["proprietaireId"] = ["Propriétaire introuvable."];
        // Une fiche supprimée ne se choisit plus.
        var supprimes = await partenaires.SupprimesAsync(ids);
        if (i.ClientId != actuel?.ClientId && supprimes.Contains(i.ClientId)) e["clientId"] = ["Ce client est supprimé : restaurez sa fiche ou choisissez-en un autre."];
        if (i.ProprietaireId is Guid p3 && p3 != actuel?.ProprietaireId && supprimes.Contains(p3)) e["proprietaireId"] = ["Cette fiche est supprimée : restaurez-la ou choisissez-en une autre."];
        return e;
    }

    private static void Appliquer(Projet p, ProjetInput i, UtilisateurFiche? commercial)
    {
        p.CommercialId = commercial?.Id;
        p.CommercialNom = commercial?.Nom;
        p.CommercialRepris = true;
        p.Libelle = i.Libelle.Trim();
        p.ClientId = i.ClientId;
        p.ProprietaireId = i.ProprietaireId;
        p.ProprietaireLibre = i.ProprietaireId is null && !string.IsNullOrWhiteSpace(i.ProprietaireLibre) ? i.ProprietaireLibre.Trim() : null;
        p.TypeConstruction = i.TypeConstruction;
        p.TypeOuvrage = i.TypeOuvrage ?? p.TypeOuvrage;
        p.Adresse = string.IsNullOrWhiteSpace(i.Adresse) ? null : i.Adresse.Trim();
        p.Ville = string.IsNullOrWhiteSpace(i.Ville) ? null : i.Ville.Trim();
        p.Description = string.IsNullOrWhiteSpace(i.Description) ? null : i.Description.Trim();
    }

    internal static async Task<ProjetDetail> ToDetail(Projet p, IPartenairesLookup partenaires)
    {
        var ids = new List<Guid> { p.ClientId };
        if (p.ProprietaireId is Guid pid) ids.Add(pid);
        var noms = await partenaires.NomsAsync(ids);

        var proprietaire = p.ProprietaireId is Guid id2 ? noms.GetValueOrDefault(id2, "") : p.ProprietaireLibre ?? "";
        return new ProjetDetail(p.Id, p.Code, p.Libelle, p.Entite, Entites.Labels.GetValueOrDefault(p.Entite, p.Entite),
            p.ClientId, noms.GetValueOrDefault(p.ClientId, ""), p.ProprietaireId, p.ProprietaireLibre, proprietaire,
            p.Adresse, p.Ville, p.DateCreation,
            p.TypeConstruction, TypesConstruction.Libelle(p.TypeConstruction), p.CommercialId, p.CommercialNom, p.Description,
            p.Statut, StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut),
            p.Bloque, p.BlocageMotif, p.BlocagePar, p.BlocageLe,
            p.Supprime, p.SuppressionMotif, p.SuppressionPar, p.SuppressionLe, p.CreePar, p.CreatedAt, p.ForfaitPropre, TypeOuvrage: p.TypeOuvrage);
    }
}
