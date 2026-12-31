using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

public record CreationInput(Guid ProjetId);
public record SystemeInput(int Torons, decimal Ancrages, decimal Gaine);
/// <param name="RemiseM2">Remise de la dalle en DH/m² ; absente : celle déjà enregistrée est gardée.</param>
public record LigneInput(Guid Id, decimal Surface, decimal RatioActif, decimal RatioPassif, List<SystemeInput>? Systemes, decimal? RatioPassifMoyen = null, bool EtageCommun = true, decimal? RemiseM2 = null, List<PoutreInput>? Poutres = null);
public record EcheanceInput(string? Label, decimal Pourcentage, bool Retenue);
public record ParametresDevisInput(int DureeValidite, string? Modalites, List<EcheanceInput>? Echeances, decimal? CoefficientPoutre = null);
public record TrancheInput(decimal APartirDe, decimal Prix);
public record ForfaitsInput(List<TrancheInput>? Tranches);

/// <summary>Le commercial et l'ingénieur d'étude viennent du projet : ils ne se saisissent pas sur le devis.</summary>
public record DevisInput(DateOnly DateDevis, int DureeValidite, string? RemiseMotif,
    List<EcheanceInput>? Echeances, string? ModalitesContrat, List<LigneInput>? Lignes, decimal? RatioPassifSaisi = null, string? Variante = null);

public static class DevisEndpoints
{
    /// <summary>Ingénieurs proposés par le filtre de la liste.</summary>
    internal static readonly string[] RolesIngenieurs = [Roles.IngenieurChef, Roles.Ingenieur];

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/devis").WithTags("Devis").RequireAuthorization(Policies.Devis);

        g.MapGet("/ingenieurs", async (IUtilisateursLookup users) =>
            Results.Ok((await users.ParRolesAsync(RolesIngenieurs)).Select(u => new { id = u.Id, nom = u.Nom })));

        // Grille unique des forfaits, par tranche de surface totale du devis.
        app.MapGet("/api/parametres/forfaits", async (DevisDbContext db, IHabilitations habilitations, ClaimsPrincipal user) => Results.Ok(ForfaitsDto(await db.ParametresAsync(), await PeutForfaitsAsync(habilitations, user))))
            .WithTags("Paramétrage").RequireAuthorization();
        app.MapPut("/api/parametres/forfaits", async (ForfaitsInput input, DevisDbContext db, IHabilitations habilitations, ClaimsPrincipal user) =>
        {
            if (!await PeutForfaitsAsync(habilitations, user)) return Results.Forbid();
            var tranches = (input.Tranches ?? []).OrderBy(t => t.APartirDe).ToList();
            if (tranches.Count == 0) return Conflit("La grille compte au moins une tranche.");
            if (tranches[0].APartirDe != 0) return Conflit("La première tranche commence à 0 m² : toute surface doit trouver son forfait.");
            if (tranches.Any(t => t.APartirDe < 0)) return Conflit("Une surface ne peut pas être négative.");
            if (tranches.Any(t => t.Prix <= 0)) return Conflit("Chaque tranche a un prix supérieur à 0.");
            if (tranches.GroupBy(t => t.APartirDe).Any(x => x.Count() > 1)) return Conflit("Deux tranches commencent à la même surface.");
            var p = await db.Parametres.FirstOrDefaultAsync();
            if (p is null) db.Parametres.Add(p = new ParametresDevis { Modalites = ParametresDevis.ModalitesParDefaut, Echeances = ParametresDevis.EcheancesParDefaut() });
            p.Forfaits = tranches.Select(t => new TrancheForfait { APartirDe = Math.Round(t.APartirDe, 2), Prix = Math.Round(t.Prix, 2) }).ToList();
            p.ModifiePar = user.UserName(); p.ModifieLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(ForfaitsDto(p, true));
        }).WithTags("Paramétrage").RequireAuthorization();

        // Tableau de bord commercial : devis en attente, à relancer, proches de l'expiration.
        // Valeurs proposées à la création d'un devis.
        app.MapGet("/api/parametres/devis", async (DevisDbContext db, ClaimsPrincipal user) => Results.Ok(ParametresDto(await db.ParametresAsync(), user)))
            .WithTags("Paramétrage").RequireAuthorization();
        app.MapPut("/api/parametres/devis", async (ParametresDevisInput input, DevisDbContext db, ClaimsPrincipal user) =>
        {
            if (!PeutParametrer(user)) return Results.Forbid();
            if (input.DureeValidite is < 1 or > 365) return Conflit("La durée de validité est comprise entre 1 et 365 jours.");
            var echeances = input.Echeances ?? [];
            if (echeances.Any(x => x.Pourcentage <= 0 || string.IsNullOrWhiteSpace(x.Label))) return Conflit("Chaque échéance a un libellé et un pourcentage supérieur à 0.");
            if (echeances.Sum(x => x.Pourcentage) > 100) return Conflit("Le total des échéances ne peut pas dépasser 100 %.");
            if (echeances.Count(x => x.Retenue) > 1) return Conflit("Une seule retenue de garantie est possible.");
            if (input.CoefficientPoutre is <= 0 or > 100) return Conflit("Le coefficient des poutres est supérieur à 0 et au plus égal à 100.");
            var p = await db.Parametres.FirstOrDefaultAsync();
            if (p is null) db.Parametres.Add(p = new ParametresDevis());
            if (input.CoefficientPoutre is { } coefficient) p.CoefficientPoutre = Math.Round(coefficient, 3);
            p.DureeValidite = input.DureeValidite;
            p.Modalites = string.IsNullOrWhiteSpace(input.Modalites) ? null : input.Modalites.Trim();
            p.Echeances = echeances.Select(x => new Echeance { Label = x.Label!.Trim(), Pourcentage = x.Pourcentage, Retenue = x.Retenue }).ToList();
            p.ModifiePar = user.UserName(); p.ModifieLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(ParametresDto(p, user));
        }).WithTags("Paramétrage").RequireAuthorization();

        g.MapGet("/tableau-de-bord", async (DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, string? entite) =>
        {
            await db.ExpirerAsync();
            var jour = HeureMaroc.Aujourdhui;
            var debutMois = new DateTime(jour.Year, jour.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var tous = await db.Devis.AsNoTracking().Where(d => string.IsNullOrEmpty(entite) || d.Entite == entite).ToListAsync();
            var attente = tous.Where(d => d.Etat == EtatsDevis.Envoye).ToList();
            var relancer = attente.Where(d => d.EnvoyeLe is { } e && jour.DayNumber - HeureMaroc.Jour(e).DayNumber >= DevisEtatsEndpoints.JoursAvantRelance).OrderBy(d => d.EnvoyeLe).ToList();
            var expirent = attente.Where(d => d.Echeance.DayNumber - jour.DayNumber <= 7).OrderBy(d => d.Echeance).ToList();
            var infos = await projets.ProjetsAsync(attente.Select(d => d.ProjetId));
            var noms = await partenaires.NomsAsync(infos.Values.Select(p => p.ClientId));
            object Ligne(DevisEntete d) => new
            {
                id = d.Id, numero = d.Numero, version = d.Version, totalTTC = d.TotalTTC, echeance = d.Echeance, envoyeLe = d.EnvoyeLe,
                client = infos.GetValueOrDefault(d.ProjetId) is { } p ? noms.GetValueOrDefault(p.ClientId, "") : "",
                joursDepuisEnvoi = d.EnvoyeLe is { } e ? jour.DayNumber - HeureMaroc.Jour(e).DayNumber : 0, joursAvantExpiration = d.Echeance.DayNumber - jour.DayNumber,
            };
            return Results.Ok(new
            {
                enAttente = attente.Count, montantEnAttente = attente.Sum(d => d.TotalTTC), aRelancer = relancer.Select(Ligne), expirent = expirent.Select(Ligne),
                validesMois = tous.Count(d => d.ValideLe >= debutMois), envoyesMois = tous.Count(d => d.EnvoyeLe >= debutMois),
            });
        });

        // Valeurs proposées par les filtres de la liste : commerciaux et projets qui ont au moins un devis.
        g.MapGet("/filtres", async (DevisDbContext db, IProjetsLookup projets) =>
        {
            var commerciaux = await db.Devis.AsNoTracking().Where(d => d.CommercialId != null).Select(d => new { d.CommercialId, d.CommercialNom }).Distinct().ToListAsync();
            var infos = await projets.ProjetsAsync(await db.Devis.AsNoTracking().Select(d => d.ProjetId).Distinct().ToListAsync());
            return Results.Ok(new
            {
                commerciaux = commerciaux.GroupBy(c => c.CommercialId).Select(c => new { id = c.Key, nom = c.First().CommercialNom ?? "" }).OrderBy(c => c.nom),
                projets = infos.Values.OrderBy(p => p.Code).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle }),
            });
        });

        // Devis à traiter, pour le chiffre du menu. Un ingénieur compte ses brouillons ; les autres fonctions, tous les brouillons et les devis à créer.
        g.MapGet("/a-traiter", async (DevisDbContext db, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var brouillons = db.Devis.AsNoTracking().Where(d => d.Etat == EtatsDevis.Brouillon);
            var moi = user.UserId();
            if (user.IsInRole(Roles.Ingenieur)) return Results.Ok(new { nb = await brouillons.CountAsync(d => d.IngenieurId == moi) });
            return Results.Ok(new { nb = await brouillons.CountAsync() + (await ACreer(db, projets)).Count });
        });

        // Devis à créer : les projets non supprimés qui n'ont encore aucun devis, filtrés comme la liste (texte, projet, commercial).
        g.MapGet("/a-creer", async (DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ClaimsPrincipal user, string? q, Guid? projetId, Guid? commercial) =>
        {
            var liste = (await ACreer(db, projets)).Where(p => (projetId is null || p.Id == projetId) && (commercial is null || p.CommercialId == commercial)).ToList();
            var noms = await partenaires.NomsAsync(liste.Select(p => p.ClientId).Distinct());
            var texte = q?.Trim();
            return Results.Ok(new
            {
                peutCreer = DevisEtatsEndpoints.PeutEcrire(user),
                items = liste.Select(p => new
                {
                    projetId = p.Id, projetCode = p.Code, projet = p.Libelle, entite = p.Entite, client = noms.GetValueOrDefault(p.ClientId, ""),
                    commercial = p.CommercialNom, dalles = p.Dalles, surface = p.Surface, cree = p.Cree,
                }).Where(x => string.IsNullOrEmpty(texte) || x.projetCode.Contains(texte, StringComparison.OrdinalIgnoreCase)
                    || x.projet.Contains(texte, StringComparison.OrdinalIgnoreCase) || x.client.Contains(texte, StringComparison.OrdinalIgnoreCase)),
            });
        });

        // Liste filtrée par état, texte, projet, commercial, date du devis et ingénieur ; « sansIngenieur » ajoute à l'ingénieur choisi
        // les devis qui n'en ont pas (vue d'un ingénieur : les siens et ceux à prendre), ou les montre seuls.
        g.MapGet("/", async (DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, ClaimsPrincipal user,
            string? etat, Guid? projetId, string? q, Guid? ingenieur, bool? sansIngenieur, Guid? commercial, DateOnly? du, DateOnly? au, int page = 1, int pageSize = 20) =>
        {
            await db.ExpirerAsync();
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = db.Devis.AsNoTracking();
            if (projetId is Guid pid) query = query.Where(d => d.ProjetId == pid);
            if (ingenieur is Guid ing) query = sansIngenieur == true ? query.Where(d => d.IngenieurId == ing || d.IngenieurId == null) : query.Where(d => d.IngenieurId == ing);
            else if (sansIngenieur == true) query = query.Where(d => d.IngenieurId == null);
            if (commercial is Guid com) query = query.Where(d => d.CommercialId == com);
            if (du is DateOnly d1) query = query.Where(d => d.DateDevis >= d1);
            if (au is DateOnly d2) query = query.Where(d => d.DateDevis <= d2);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                var ids = await projets.RechercherAsync(q);
                query = query.Where(d => EF.Functions.ILike(d.Numero, like) || ids.Contains(d.ProjetId));
            }
            var parEtat = await query.GroupBy(d => d.Etat).Select(x => new { Etat = x.Key, Nb = x.Count() }).ToListAsync();
            if (!string.IsNullOrWhiteSpace(etat)) query = query.Where(d => d.Etat == etat);
            var total = await query.CountAsync();
            var rows = await query.Include(d => d.Lignes).OrderByDescending(d => d.CreatedAt)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            var infos = await projets.ProjetsAsync(rows.Select(r => r.ProjetId));
            // Avancement d'un brouillon : il dépend des fichiers ADAPT lus pour ses dalles.
            var avecFichiers = new Dictionary<Guid, HashSet<Guid>>();
            foreach (var pid2 in rows.Where(r => r.Etat == EtatsDevis.Brouillon).Select(r => r.ProjetId).Distinct())
                avecFichiers[pid2] = (await projets.ProjetAsync(pid2, avecDalles: true))?.Dalles.Where(x => x.Adapt is { AvecPt: true }).Select(x => x.Id).ToHashSet() ?? [];
            var noms = await partenaires.NomsAsync(infos.Values.Select(p => p.ClientId));
            // Devis validés de la page : lesquels ont déjà leur devis signé par le client.
            var sansSigne = new HashSet<Guid>();
            foreach (var v in rows.Where(r => r.Etat == EtatsDevis.Valide))
                if (await fichiers.NombreAsync(IDevisDocuments.ContexteSigne, v.Id) == 0) sansSigne.Add(v.Id);
            // Brouillons supprimables : leurs documents, pour avertir avant de les perdre avec le devis.
            var documents = new Dictionary<Guid, int>();
            foreach (var v in rows.Where(SuppressionDevis.Supprimable))
                documents[v.Id] = await NombreDocumentsAsync(fichiers, v.Id);
            return Results.Ok(new
            {
                items = rows.Select(d =>
                {
                    var p = infos.GetValueOrDefault(d.ProjetId);
                    return new
                    {
                        id = d.Id, numero = d.Numero, variante = d.Variante, entite = d.Entite, version = d.Version, projetId = d.ProjetId,
                        projet = p?.Libelle ?? "", projetCode = p?.Code ?? "", client = p is null ? "" : noms.GetValueOrDefault(p.ClientId, ""),
                        commercial = d.CommercialNom, ingenieur = d.IngenieurNom, ingenieurId = d.IngenieurId, modifiable = d.Etat == EtatsDevis.Brouillon && DevisEtatsEndpoints.PeutEcrire(user), etat = d.Etat, etatLabel = EtatsDevis.Labels.GetValueOrDefault(d.Etat, d.Etat),
                        dateDevis = d.DateDevis, echeance = d.Echeance, totalTTC = d.TotalTTC,
            info = DevisEtatsEndpoints.Info(d), alerte = DevisEtatsEndpoints.Alerte(d),
                        avancement = Avancement(d, avecFichiers.GetValueOrDefault(d.ProjetId)),
                        pdfSigne = d.Etat == EtatsDevis.Valide ? !sansSigne.Contains(d.Id) : (bool?)null,
                        supprimable = SuppressionDevis.Supprimable(d) && DevisEtatsEndpoints.PeutEcrire(user),
                        documents = documents.GetValueOrDefault(d.Id),
                    };
                }),
                total, page, pageSize,
                compteurs = EtatsDevis.Labels.Select(e => new { etat = e.Key, label = e.Value, nb = parEtat.FirstOrDefault(x => x.Etat == e.Key)?.Nb ?? 0 }),
            });
        });

        g.MapGet("/{id:guid}", async (Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, PerimetreIngenieur perimetre, ClaimsPrincipal user) =>
        {
            await db.ExpirerAsync();
            var d = await db.Devis.AsNoTracking().Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
            return d is null ? Results.NotFound() : Results.Ok(await Detail(d, projets, partenaires, user, db, fichiers, !await perimetre.PeutModifierAsync(user, PerimetreIngenieur.Projet, d.ProjetId)));
        });

        g.MapPost("/", async (CreationInput input, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IIngenieurEtude etude, ClaimsPrincipal user) =>
        {
            if (!DevisEtatsEndpoints.PeutEcrire(user)) return Results.Forbid();
            var projet = await projets.ProjetAsync(input.ProjetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            if (projet.Dalles.Count == 0) return Conflit("Ajoutez au moins une dalle au projet avant de créer un devis.");

            var aujourdhui = HeureMaroc.Aujourdhui;
            await using var tx = await db.Database.BeginTransactionAsync();
            var prm = await db.ParametresAsync();
            // L'ingénieur du devis est l'ingénieur d'étude du projet (2026-12-26) ; le premier devis en donne un au projet qui n'en a pas.
            var ingenieur = await etude.ActuelAsync(projet.Id, !await db.Devis.AnyAsync(x => x.ProjetId == projet.Id), user.UserId(), user.UserName());
            var d = new DevisEntete
            {
                Entite = projet.Entite, Numero = $"DEV-{await db.NumeroSuivantAsync($"devis:{projet.Entite}:{aujourdhui.Year}"):00000}-{aujourdhui.Year}", ProjetId = projet.Id, DateDevis = aujourdhui,
                CreePar = user.UserName(), ModalitesContrat = EstPoutre(projet) ? SansSurface(prm.Modalites) : prm.Modalites, DureeValidite = prm.DureeValidite,
                ParPoutres = EstPoutre(projet),
                CommercialId = projet.CommercialId, CommercialNom = projet.CommercialNom, IngenieurId = ingenieur?.Id, IngenieurNom = ingenieur?.Nom,
                Evenements = [new EvenementDevis { Quoi = "Devis créé", Qui = user.UserName() }],
                Echeances = prm.Echeances.Select(x => new Echeance { Label = x.Label, Pourcentage = x.Pourcentage, Retenue = x.Retenue }).ToList(),
                Lignes = projet.Dalles.Select((dalle, i) =>
                {
                    var l = new LigneDevis { DalleId = dalle.Id, Ordre = i, Reference = dalle.Reference, Emplacement = dalle.Emplacement, Surface = dalle.Surface };
                    RepriseAdapt(l, dalle);
                    return l;
                }).ToList(),
            };
            Calcul.Recalculer(d, prm.Forfaits, await Exonere(projet, partenaires), projet.ForfaitImpose, prm.CoefficientPoutre);
            db.Devis.Add(d);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/devis/{d.Id}", await Detail(d, projets, partenaires, user, db, fichiers));
        });

        g.MapPost("/{id:guid}/adapt", ReprendreAdapt);

        // Un PTTotal par poutre : lu et gardé au « Dossier Phase Devis », les valeurs vont dans la grille.
        g.MapPost("/{id:guid}/pttotal", async (Guid id, IFormFile fichier, DevisDbContext db, ILecturePoutre lecture, IFichiersContenu depot, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!DevisEtatsEndpoints.PeutEcrire(user)) return Results.Forbid();
            var d = await db.Devis.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null) return Results.NotFound();
            if (d.Etat != EtatsDevis.Brouillon) return Conflit("Seul un devis en brouillon est modifiable. Créez une nouvelle version.");
            return await SaisiePoutres.LirePttotalAsync(fichier, IDevisDocuments.ContexteTravail, d.Id, lecture, depot, user, ct);
        }).DisableAntiforgery();

        g.MapPut("/{id:guid}", async (Guid id, DevisInput input, DevisDbContext db, IProjetsLookup projets,
            IPartenairesLookup partenaires, IFichiersLookup fichiers, IIngenieurEtude etude, IProjetsStatut statut, ClaimsPrincipal user) =>
        {
            if (!DevisEtatsEndpoints.PeutEcrire(user)) return Results.Forbid();
            var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Etat != EtatsDevis.Brouillon) return Conflit("Seul un devis en brouillon est modifiable. Créez une nouvelle version.");
            var projet = await projets.ProjetAsync(d.ProjetId, avecDalles: true);
            if (projet is null) return Results.NotFound();

            var e = new Dictionary<string, string[]>();
            if (input.DureeValidite is < 1 or > 365) e["dureeValidite"] = ["La durée de validité est comprise entre 1 et 365 jours."];
            if (input.Variante?.Trim().Length > 80) e["variante"] = ["Le nom de la variante compte au plus 80 caractères."];
            if (input.RatioPassifSaisi is < 0 or > 1000) e["ratioPassifSaisi"] = ["Le ratio passif saisi doit être compris entre 0 et 1 000 kg/m²."];
            // Remises de toutes les dalles telles qu'elles seront après l'enregistrement : le motif est commun au devis.
            var remises = d.Lignes.ToDictionary(l => l.Id, l => Math.Round((input.Lignes ?? []).FirstOrDefault(x => x.Id == l.Id)?.RemiseM2 ?? l.RemiseM2, 2));
            var remise = remises.Values.Any(r => r > 0);
            if (remise && string.IsNullOrWhiteSpace(input.RemiseMotif)) e["remiseMotif"] = ["Le motif est obligatoire dès qu'une dalle a une remise."];
            else if (remise && input.RemiseMotif!.Trim().Length > 500) e["remiseMotif"] = ["Le motif de la remise compte au plus 500 caractères."];
            var echeances = input.Echeances ?? [];
            if (echeances.Any(x => x.Pourcentage <= 0 || string.IsNullOrWhiteSpace(x.Label))) e["echeances"] = ["Chaque échéance a un libellé et un pourcentage supérieur à 0."];
            else if (echeances.Sum(x => x.Pourcentage) > 100) e["echeances"] = ["Le total des échéances ne peut pas dépasser 100 %."];
            else if (echeances.Count(x => x.Retenue) > 1) e["echeances"] = ["Une seule retenue de garantie est possible."];
            // Types d'ancrage : ceux de la liste, ou ceux déjà enregistrés sur ce devis.
            var dejaSaisis = d.Lignes.SelectMany(l => l.Systemes.Select(s => s.Torons)).ToHashSet();
            foreach (var l in input.Lignes ?? [])
            {
                if (l.RatioPassifMoyen is > 1000)
                    e["lignes"] = ["Le ratio passif moyen d'une dalle doit être compris entre 0 et 1 000 kg/m²."];
                else if (l.RatioActif < 0 || l.RatioPassif < 0 || l.RatioPassifMoyen < 0 || (l.Systemes ?? []).Any(s => s.Torons is < 1 or > 99 || s.Ancrages < 0 || s.Gaine < 0))
                    e["lignes"] = ["Les ratios, ancrages et gaines ne peuvent pas être négatifs."];
                else if ((l.Systemes ?? []).FirstOrDefault(s => (s.Ancrages > 0 || s.Gaine > 0) && !SystemesAncrage.Existe(s.Torons) && !dejaSaisis.Contains(s.Torons)) is { } inconnu)
                    e["lignes"] = [$"Type d'ancrage S{inconnu.Torons} inconnu : les types existants sont {SystemesAncrage.Liste}."];
            }
            if (SaisiePoutres.Refus(input.Lignes ?? [], SaisiePoutres.Torons(d.Lignes.Select(l => l.Poutres))) is { } refusPoutres) e["lignes"] = [refusPoutres];
            var poutres = EstPoutre(projet);
            var prm = await db.ParametresAsync();
            // Une remise ne dépasse pas le prix de sa dalle : contrôle sur les prix à venir, avant toute écriture (la surface va sur la dalle).
            if (!e.ContainsKey("lignes") && Remises.Refus(Essai(d, input.Lignes ?? [], remises, projet, prm)) is { Count: > 0 } refusRemise) e["remises"] = [.. refusRemise];
            if (e.Count > 0) return Results.ValidationProblem(e);

            // Surface modifiée depuis le devis : elle s'enregistre sur la dalle, qui reste la seule source de la surface.
            // Seule compte une surface changée par rapport à celle du devis : une surface inchangée laisse la dalle telle quelle,
            // même si elle a été modifiée entre-temps depuis la fiche des dalles (le brouillon la reprend alors ci-dessous).
            var refusSurface = new List<string>();
            foreach (var li in poutres ? [] : input.Lignes ?? [])
            {
                var l = d.Lignes.FirstOrDefault(x => x.Id == li.Id);
                var dalle = l is null ? null : projet.Dalles.FirstOrDefault(x => x.Id == l.DalleId);
                if (dalle is null || Math.Round(li.Surface, 2) == l!.Surface || Math.Round(li.Surface, 2) == dalle.Surface) continue;
                if (await statut.ModifierSurfaceDalleAsync(projet.Id, dalle.Id, li.Surface) is { } refus) refusSurface.Add(refus);
            }
            if (refusSurface.Count > 0) return Conflit(string.Join(" ", refusSurface));
            projet = await projets.ProjetAsync(d.ProjetId, avecDalles: true) ?? projet;

            var (avant, ingenieurAvant) = (ValidationDevis.Contenu(d), d.IngenieurId);
            d.DateDevis = input.DateDevis;
            d.DureeValidite = input.DureeValidite;
            d.Variante = string.IsNullOrWhiteSpace(input.Variante) ? null : input.Variante.Trim();
            var ingenieur = await etude.ActuelAsync(d.ProjetId, premierDevis: false, user.UserId(), user.UserName());
            EtudesDevis.Reprendre(db, d, ingenieur?.Id, ingenieur?.Nom, user.UserName());
            // Le commercial est celui du projet : un brouillon reprend le commercial à jour.
            d.CommercialId = projet.CommercialId; d.CommercialNom = projet.CommercialNom;
            d.RatioPassifSaisi = input.RatioPassifSaisi is > 0 ? Math.Round(input.RatioPassifSaisi.Value, 2) : null;
            d.RemiseMotif = remise ? input.RemiseMotif!.Trim() : null;
            d.Echeances = echeances.Select(x => new Echeance { Label = x.Label!.Trim(), Pourcentage = x.Pourcentage, Retenue = x.Retenue }).ToList();
            d.ModalitesContrat = string.IsNullOrWhiteSpace(input.ModalitesContrat) ? null : input.ModalitesContrat.Trim();
            foreach (var li in input.Lignes ?? [])
            {
                var l = d.Lignes.FirstOrDefault(x => x.Id == li.Id);
                if (l is null) continue;
                l.RatioActif = li.RatioActif;
                l.RatioPassif = li.RatioPassif;
                // Vide ou zéro : la dalle suit le ratio passif moyen du devis.
                l.RatioPassifMoyen = li.RatioPassifMoyen is > 0 ? Math.Round(li.RatioPassifMoyen.Value, 2) : null;
                l.EtageCommun = li.EtageCommun;
                l.RemiseM2 = remises[l.Id];
                l.Systemes = SystemesSaisis(li);
                if (li.Poutres is not null) l.Poutres = SaisiePoutres.Lire(li.Poutres);
            }
            d.ParPoutres = poutres;
            // La surface vient toujours de la dalle : un brouillon reprend la surface à jour du projet.
            foreach (var l in d.Lignes)
                if (projet.Dalles.FirstOrDefault(x => x.Id == l.DalleId) is { } dalle) { l.Surface = dalle.Surface; l.Reference = dalle.Reference; l.Emplacement = dalle.Emplacement; }
            Calcul.Recalculer(d, prm.Forfaits, await Exonere(projet, partenaires), projet.ForfaitImpose, prm.CoefficientPoutre);
            d.UpdatedAt = DateTime.UtcNow;
            // Reprendre seulement l'ingénieur du projet laisse la relecture valable (décidé le 2026-12-22) ; tout autre enregistrement la remet à faire.
            if ((d.IngenieurId == ingenieurAvant || ValidationDevis.Contenu(d) != avant) && ValidationDevis.ReinitialiserRevue(d)) db.Add(new EvenementDevis { DevisId = d.Id, Quoi = "Brouillon modifié : la relecture est à refaire", Qui = user.UserName() });
            await db.SaveChangesAsync();
            return Results.Ok(await Detail(d, projets, partenaires, user, db, fichiers));
        });

        // Suppression d'un brouillon sans chiffrage (jamais émis : ni envoyé ni signé). Un brouillon qui avait remplacé une version la rend à son état d'avant.
        g.MapDelete("/{id:guid}", async (Guid id, DevisDbContext db, ClaimsPrincipal user) =>
        {
            if (!DevisEtatsEndpoints.PeutEcrire(user)) return Results.Forbid();
            var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Etat != EtatsDevis.Brouillon) return Conflit("Seul un brouillon se supprime : un devis envoyé ne se supprime pas, il se rejette avec un motif.");
            if (!SuppressionDevis.SansDonnees(d)) return Conflit("Ce brouillon est déjà chiffré (ratios, ancrages ou gaines saisis sur des dalles) : seul un brouillon sans chiffrage se supprime.");
            if (d.Version > 1 && await db.Devis.FirstOrDefaultAsync(x => x.Entite == d.Entite && x.Numero == d.Numero && x.Version == d.Version - 1) is { } precedente
                && ValidationDevis.EtatAvantRemplacement(precedente) is { } etat)
            {
                precedente.Etat = etat; precedente.RemplaceLe = null; precedente.UpdatedAt = DateTime.UtcNow;
                db.Evenements.Add(new EvenementDevis { DevisId = precedente.Id, Quoi = $"La version {d.Version}, un brouillon, a été supprimée : cette version reprend son état", Qui = user.UserName() });
            }
            db.Devis.Remove(d);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    /// <summary>Brouillon : reprend les données ADAPT de toutes les dalles qui en ont, puis recalcule.</summary>
    internal static async Task<IResult> ReprendreAdapt(Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, ClaimsPrincipal user)
    {
        if (!DevisEtatsEndpoints.PeutEcrire(user)) return Results.Forbid();
        var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return Results.NotFound();
        if (d.Etat != EtatsDevis.Brouillon) return Conflit("Seul un devis en brouillon est modifiable. Créez une nouvelle version.");
        var projet = await projets.ProjetAsync(d.ProjetId, avecDalles: true);
        if (projet is null) return Results.NotFound();
        if (EstPoutre(projet)) return Conflit("Projet Poutre : chaque poutre reçoit son propre fichier PTTotal.");
        var reprises = d.Lignes.Count(l => projet.Dalles.FirstOrDefault(x => x.Id == l.DalleId) is { } dalle && RepriseAdapt(l, dalle));
        if (reprises == 0) return Conflit("Aucune dalle de ce devis n'a de fichiers ADAPT importés : déposez d'abord les fichiers PTTotal et RebarTotal.");
        foreach (var l in d.Lignes)
            if (projet.Dalles.FirstOrDefault(x => x.Id == l.DalleId) is { } dalle) l.Surface = dalle.Surface;
        Calcul.Recalculer(d, (await db.ParametresAsync()).Forfaits, await Exonere(projet, partenaires), projet.ForfaitImpose);
        if (Remises.Journal(Remises.Ramener(d)) is { } journal) db.Add(new EvenementDevis { DevisId = d.Id, Quoi = journal, Qui = user.UserName() });
        d.UpdatedAt = DateTime.UtcNow;
        ValidationDevis.ReinitialiserRevue(d);
        db.Add(new EvenementDevis { DevisId = d.Id, Quoi = $"Données ADAPT reprises pour {reprises} dalle(s)", Qui = user.UserName() });
        await db.SaveChangesAsync();
        return Results.Ok(await Detail(d, projets, partenaires, user, db, fichiers));
    }

    /// <summary>Systèmes d'une ligne saisie : ceux qui ont un ancrage ou une gaine, une fois chacun.</summary>
    private static List<SystemeLigne> SystemesSaisis(LigneInput li) =>
        (li.Systemes ?? []).Where(s => s.Ancrages > 0 || s.Gaine > 0).GroupBy(s => s.Torons).Select(x => x.First())
            .OrderBy(s => s.Torons).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();

    /// <summary>Le devis tel que la saisie le donnerait, sans rien écrire : mêmes surfaces, ratios et forfait que l'enregistrement.</summary>
    private static DevisEntete Essai(DevisEntete d, List<LigneInput> saisies, Dictionary<Guid, decimal> remises, ProjetResume projet, ParametresDevis prm)
    {
        var essai = new DevisEntete
        {
            ParPoutres = EstPoutre(projet),
            Lignes = d.Lignes.Select(l =>
            {
                var li = saisies.FirstOrDefault(x => x.Id == l.Id);
                var dalle = projet.Dalles.FirstOrDefault(x => x.Id == l.DalleId);
                // Seule une surface changée dans le devis compte ; sinon celle de la dalle fait foi.
                var surface = dalle is null ? l.Surface : li is null || Math.Round(li.Surface, 2) == l.Surface ? dalle.Surface : Math.Round(li.Surface, 2);
                return new LigneDevis
                {
                    Ordre = l.Ordre, Reference = dalle?.Reference ?? l.Reference, Emplacement = dalle?.Emplacement ?? l.Emplacement, Surface = surface,
                    RatioActif = li?.RatioActif ?? l.RatioActif, Systemes = li is null ? l.Systemes : SystemesSaisis(li), RemiseM2 = remises[l.Id],
                    Poutres = Poutres.Copier(li?.Poutres is { } saisies2 && SaisiePoutres.Refus([li], new HashSet<int>()) is null ? SaisiePoutres.Lire(saisies2) : l.Poutres),
                };
            }).ToList(),
        };
        Calcul.Recalculer(essai, prm.Forfaits, exonereTva: false, projet.ForfaitImpose, prm.CoefficientPoutre);
        return essai;
    }

    /// <summary>
    /// Reprise des exports ADAPT de la dalle : ratios actif et passif, puis par type d'ancrage le nombre de câbles (ancrages)
    /// et le cumul de Tendon/Duct Length (gaine). Sans import ADAPT, la ligne reste telle quelle.
    /// Un seul export lu : seule sa part est reprise (PTTotal : ratio actif et câbles ; RebarTotal : ratio passif).
    /// </summary>
    internal static bool RepriseAdapt(LigneDevis l, DalleResume dalle)
    {
        if (dalle.Adapt is not { } a) return false;
        if (a.AvecPt)
        {
            l.RatioActif = a.RatioActif;
            l.Systemes = a.Systemes.OrderBy(s => s.Torons).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();
        }
        if (a.AvecRebar) l.RatioPassif = a.RatioPassif;
        return a.AvecPt || a.AvecRebar;
    }

    /// <summary>Où en est un devis, pour la liste : fichiers ADAPT et chiffrage d'un brouillon, puis envoi, signature et issue.</summary>
    internal static object Avancement(DevisEntete d, HashSet<Guid>? dallesAvecFichiers)
    {
        if (d.Etat != EtatsDevis.Brouillon)
            return new
            {
                titre = d.Etat switch
                {
                    EtatsDevis.Envoye => d.SignePar is null ? "Envoyé, à signer" : "Signé et envoyé",
                    EtatsDevis.Valide => "Validé par le client", EtatsDevis.Expire => "Expiré sans réponse",
                    EtatsDevis.Remplace => "Remplacé par une nouvelle version", _ => "Rejeté",
                },
                detail = (string?)null, etape = 3,
            };
        if (d.ParPoutres)
        {
            var completes = d.Lignes.Count(l => l.Poutres.Count > 0 && l.Poutres.All(p => p.Poids > 0));
            var detail = $"Poutres chiffrées : {completes} dalle{(completes > 1 ? "s" : "")} sur {d.Lignes.Count}";
            if (d.RevueEtat == RevuesDevis.Validee) return new { titre = "Validé en interne, à envoyer", detail = (string?)detail, etape = 3 };
            if (d.RevueEtat == RevuesDevis.Refusee) return new { titre = "Refusé à la relecture, à corriger", detail = (string?)d.RevueRemarque, etape = 2 };
            return d.Lignes.Count > 0 && completes == d.Lignes.Count ? new { titre = "Chiffré, à faire valider", detail = (string?)detail, etape = 3 }
                : d.TotalHT > 0 ? new { titre = "Chiffrage à compléter", detail = (string?)detail, etape = 2 }
                : new { titre = "Poutres à saisir", detail = (string?)"Un fichier PTTotal par poutre, ou saisie à la main", etape = 1 };
        }
        var lus = d.Lignes.Count(l => dallesAvecFichiers?.Contains(l.DalleId) == true);
        var fichiers = lus == 0 ? "Aucun fichier ADAPT" : $"Fichiers ADAPT : {lus} dalle{(lus > 1 ? "s" : "")} sur {d.Lignes.Count}";
        var chiffre = d.Lignes.Count > 0 && d.Lignes.All(l => l.PrixM2 > 0 && l.RatioActif > 0);
        if (d.RevueEtat == RevuesDevis.Validee) return new { titre = "Validé en interne, à envoyer", detail = (string?)fichiers, etape = 3 };
        if (d.RevueEtat == RevuesDevis.Refusee) return new { titre = "Refusé à la relecture, à corriger", detail = (string?)d.RevueRemarque, etape = 2 };
        return chiffre ? new { titre = "Chiffré, à faire valider", detail = (string?)fichiers, etape = 3 }
            : lus > 0 || d.TotalHT > 0 ? new { titre = "Chiffrage à compléter", detail = (string?)fichiers, etape = 2 }
            : new { titre = "Fichiers ADAPT à déposer", detail = (string?)"Ou saisie à la main", etape = 1 };
    }

    private static async Task<IReadOnlyList<ProjetSansDevis>> ACreer(DevisDbContext db, IProjetsLookup projets) =>
        await projets.SansDevisAsync(await db.Devis.AsNoTracking().Select(d => d.ProjetId).Distinct().ToListAsync());

    internal static bool PeutParametrer(ClaimsPrincipal u) => u.IsInRole(Roles.Directeur) || u.IsInRole(Roles.ChefProjet) || u.IsInRole(Roles.ResponsableAdministratif);
    private static object ParametresDto(ParametresDevis p, ClaimsPrincipal user) => new
    {
        dureeValidite = p.DureeValidite, modalites = p.Modalites, coefficientPoutre = p.CoefficientPoutre, modifiable = PeutParametrer(user), modifiePar = p.ModifiePar, modifieLe = p.ModifieLe,
        echeances = p.Echeances.Select(x => new { label = x.Label, pourcentage = x.Pourcentage, retenue = x.Retenue }),
    };

    /// <summary>Grille des forfaits : niveau « écriture » du module Prix forfaitaires.</summary>
    internal static async Task<bool> PeutForfaitsAsync(IHabilitations habilitations, ClaimsPrincipal u) =>
        await habilitations.NiveauAsync(u, Habilitations.Forfaits) >= Habilitations.Ecriture;

    private static object ForfaitsDto(ParametresDevis p, bool modifiable) => new
    {
        modifiable, modifiePar = p.ModifiePar, modifieLe = p.ModifieLe,
        tranches = p.Forfaits.OrderBy(t => t.APartirDe).Select(t => new { aPartirDe = t.APartirDe, prix = t.Prix }),
    };

    internal static bool EstPoutre(ProjetResume projet) => projet.TypeOuvrage == TypesOuvrage.PoutrePostTension;

    /// <summary>Modalités d'une offre de poutres : sans les lignes au m² des modalités par défaut.</summary>
    private static string? SansSurface(string? modalites) => modalites is null ? null
        : string.Join('\n', modalites.Split('\n').Select(l => string.Join(". ", l.Split(". ").Where(x => !x.Contains("m²"))).TrimEnd()).Where(l => l.Length > 0).Select(l => l.EndsWith('.') ? l : l + "."));

    internal static IResult Conflit(string message) => Results.Conflict(new { message });

    internal static async Task<bool> Exonere(ProjetResume projet, IPartenairesLookup partenaires) =>
        (await partenaires.FichesAsync([projet.ClientId])).GetValueOrDefault(projet.ClientId)?.ExonereTva ?? false;

    /// <summary>Documents du devis : Dossier de l'offre et Dossier Phase Devis.</summary>
    internal static async Task<int> NombreDocumentsAsync(IFichiersLookup fichiers, Guid devisId) =>
        await fichiers.NombreAsync(IDevisDocuments.ContexteDocuments, devisId) + await fichiers.NombreAsync(IDevisDocuments.ContexteTravail, devisId);

    internal static async Task<object> Detail(DevisEntete d, IProjetsLookup projets, IPartenairesLookup partenaires, ClaimsPrincipal user, DevisDbContext db, IFichiersLookup fichiers, bool autreIngenieur = false)
    {
        var derniere = !await db.Devis.AnyAsync(x => x.Entite == d.Entite && x.Numero == d.Numero && x.Version > d.Version);
        var brouillon = d.Etat == EtatsDevis.Brouillon;
        // Un brouillon a besoin des dalles : il signale celles dont les fichiers ADAPT sont importés.
        var p = await projets.ProjetAsync(d.ProjetId, avecDalles: brouillon);
        var client = p is null ? null : (await partenaires.FichesAsync([p.ClientId])).GetValueOrDefault(p.ClientId);
        // Grille en vigueur, pour le calcul en direct d'un brouillon.
        var prm = brouillon ? await db.ParametresAsync() : null;
        var grille = prm?.Forfaits.OrderBy(t => t.APartirDe).Select(t => new { aPartirDe = t.APartirDe, prix = t.Prix }).ToList() ?? [];
        // Un brouillon suit le type d'ouvrage du projet et le coefficient en vigueur, comme à son enregistrement.
        var parPoutres = brouillon && p is not null ? EstPoutre(p) : d.ParPoutres;
        return new
        {
            id = d.Id, numero = d.Numero, variante = d.Variante, version = d.Version, etat = d.Etat, etatLabel = EtatsDevis.Labels.GetValueOrDefault(d.Etat, d.Etat),
            projetId = d.ProjetId, projet = p?.Libelle, projetCode = p?.Code, entite = p?.Entite, typeConstruction = p?.TypeConstruction, typeLabel = p?.TypeLabel ?? p?.TypeConstruction,
            client = client?.Nom, exonereTva = d.ExonereTva, parPoutres, coefficientPoutre = prm?.CoefficientPoutre ?? d.CoefficientPoutre,
            dateDevis = d.DateDevis, dureeValidite = d.DureeValidite, echeance = d.Echeance,
            // Un brouillon affiche le commercial à jour du projet ; un devis émis garde celui de son émission.
            commercial = brouillon && p is not null ? p.CommercialNom : d.CommercialNom,
            ingenieurId = d.IngenieurId, ingenieur = d.IngenieurNom,
            forfaitPropre = brouillon ? p?.ForfaitPropre : null, forfaitType = brouillon ? p?.ForfaitType : null, ancienCalcul = d.AncienCalcul, remiseM2 = d.RemiseM2, remiseMotif = d.RemiseMotif, ratioPassifSaisi = d.RatioPassifSaisi,
            echeances = d.Echeances.Select(x => new { label = x.Label, pourcentage = x.Pourcentage, retenue = x.Retenue }),
            modalitesContrat = d.ModalitesContrat,
            forfait = d.Forfait, surfaceTotale = d.SurfaceTotale, totalHT = d.TotalHT, remiseTotale = d.RemiseTotale, tranchesForfait = grille,
            typesAncrage = SystemesAncrage.Torons,
            netHT = d.NetHT, tva = d.Tva, totalTTC = d.TotalTTC, creePar = d.CreePar, createdAt = d.CreatedAt,
            signePar = d.SignePar, signeLe = d.SigneLe, signable = d.Etat != EtatsDevis.Brouillon && d.Jeton is null && DevisEtatsEndpoints.PeutSigner(user) && !autreIngenieur,
            info = DevisEtatsEndpoints.Info(d), alerte = DevisEtatsEndpoints.Alerte(d), annuleMotif = d.AnnuleMotif,
            revue = d.Etat == EtatsDevis.Brouillon ? new { etat = d.RevueEtat, par = d.RevuePar, le = d.RevueLe, remarque = d.RevueRemarque } : null,
            // Devis validé : le devis signé et cacheté par le client est-il déposé ? Tant que non, une alerte reste affichée.
            pdfSigne = d.Etat == EtatsDevis.Valide ? await fichiers.NombreAsync(IDevisDocuments.ContexteSigne, d.Id) > 0 : (bool?)null,
            documents = await NombreDocumentsAsync(fichiers, d.Id),
            autreIngenieur, actions = DevisEtatsEndpoints.Actions(d, user, derniere, autreIngenieur, parPoutres),
            historique = d.Evenements.OrderByDescending(e => e.CreatedAt).Select(e => new { quand = e.CreatedAt, quoi = e.Quoi, qui = e.Qui }),
            lignes = d.Lignes.OrderBy(l => l.Ordre).Select(l => new
            {
                id = l.Id, dalleId = l.DalleId, reference = l.Reference, emplacement = l.Emplacement, surface = l.Surface,
                ratioActif = l.RatioActif, ratioPassif = l.RatioPassif, ratioPassifMoyen = l.RatioPassifMoyen, etageCommun = l.EtageCommun, prixM2 = l.PrixM2, montantHT = l.MontantHT, remiseM2 = l.RemiseM2, prixNet = l.PrixNet, montantNet = l.MontantNet,
                systemes = l.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
                adapt = p?.Dalles.FirstOrDefault(x => x.Id == l.DalleId)?.Adapt is not null,
                poutres = SaisiePoutres.Vue(l.Poutres),
            }),
        };
    }
}
