using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Demandes de devis (/api/commercial/demandes-devis, décidées le 2026-12-14), évolution de la demande d'étude d'une affaire (D8).
/// <list type="bullet">
/// <item>Création : droit « com_demandes_devis » en modification, client pris dans son périmètre (fiches), affaire facultative du même client et de la
/// même société. Estimation indicative gardée avec la demande ; avis à qui décide.</item>
/// <item>Décision : droit « demandes_devis_decision » (chef de projet, direction). La validation crée, par les contrats, le projet (client rattaché
/// si c'était un prospect), les affectations d'ingénieurs, un devis brouillon, copie les plans dans le projet et lie le projet à l'affaire ; l'annulation
/// exige un motif. Avis au commercial à chaque décision, à l'ingénieur du devis à la validation.</item>
/// <item>Planning des demandes (décidé le 2026-12-23) : une ligne y suit la demande dès sa création ; la validation y porte le projet, l'ingénieur du devis et la
/// date limite d'envoi, l'annulation son motif.</item>
/// <item>Indicateurs : durée moyenne de réponse sur 6 mois, demandes en attente et en retard (seuil réglé par le chef de projet, 3 jours par défaut).</item>
/// </list>
/// </summary>
public static class DemandesDevisEndpoints
{
    public record SaisieDemande(Guid? FicheId, Guid? AffaireId, string? Entite, string? Libelle, string? Ville, string? TypeConstruction, decimal? Surface,
        List<string>? Activites, string? Note);
    public record SaisieEstimation(decimal? Surface, string? TypeConstruction, List<string>? Activites);
    public record SaisieValidation(Guid? IngenieurDevisId, Guid? IngenieurExecutionId, string? Activite, Guid? PartenaireId, bool? MalgreDoublons, DateOnly? DateLimite = null);
    public record SaisieAnnulation(string? Motif);
    public record SaisieSeuil(int? Jours);

    private static string Libelle(string statut) => StatutsDemandeDevis.Labels.GetValueOrDefault(statut, statut);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/demandes-devis").WithTags("Commercial : demandes de devis").RequireAuthorization()
            .Exige(u => u.Peut(Droits.ComDemandesDevis) || ServiceDemandesDevis.PeutDecider(u), "Vous n'avez pas accès aux demandes de devis.");

        // ---------- Liste, indicateurs et listes du formulaire

        g.MapGet("/", async (string? statut, string? entite, string? q, bool? enRetard, CommercialDbContext db, ServiceDemandesDevis service,
            IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var visibles = service.Visibles(user).AsNoTracking();
            if (user.FiltreEntite(entite) is { } e) visibles = visibles.Where(d => d.Entite == e);
            var seuil = await ServiceDemandesDevis.SeuilAsync(db);
            var maintenant = DateTime.UtcNow;
            // Indicateurs sur toutes les demandes visibles de la société choisie, quels que soient les autres filtres.
            var indicateurs = DelaisDemandes.Calculer(
                (await visibles.Select(d => new { d.Statut, d.CreatedAt, d.DecideLe }).ToListAsync()).Select(d => (d.Statut, d.CreatedAt, d.DecideLe)), seuil, maintenant);
            var requete = visibles;
            if (!string.IsNullOrWhiteSpace(statut)) requete = requete.Where(d => d.Statut == statut);
            if (enRetard == true)
            {
                var limite = maintenant.AddDays(-seuil);
                requete = requete.Where(d => d.Statut == StatutsDemandeDevis.EnAttente && d.CreatedAt < limite);
            }
            if (Net(q) is { } texte)
            {
                var like = $"%{texte}%";
                var fiches = db.Fiches.Where(f => EF.Functions.ILike(f.RaisonSociale, like)).Select(f => f.Id);
                requete = requete.Where(d => EF.Functions.ILike(d.Code, like) || EF.Functions.ILike(d.Libelle, like) || EF.Functions.ILike(d.CommercialNom, like)
                    || fiches.Contains(d.FicheId));
            }
            var liste = await requete.OrderBy(d => d.Statut == StatutsDemandeDevis.EnAttente ? 0 : 1).ThenByDescending(d => d.CreatedAt).Take(500).ToListAsync();
            var clients = await NomsClientsAsync(db, liste.Select(d => d.FicheId));
            var (types, activites) = await LibellesAsync(projets);
            return Results.Ok(new
            {
                indicateurs = new
                {
                    dureeMoyenneJours = indicateurs.DureeMoyenneJours, decidees = indicateurs.Decidees, enAttente = indicateurs.EnAttente,
                    enRetard = indicateurs.EnRetard, seuil = indicateurs.Seuil, mois = DelaisDemandes.MoisIndicateur,
                },
                droits = new { creer = ServiceDemandesDevis.PeutCreer(user), decider = ServiceDemandesDevis.PeutDecider(user) },
                items = liste.Select(d => Ligne(d, clients, types, activites, seuil, maintenant)),
            });
        });

        g.MapGet("/options", async (IProjetsLookup projets, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            var types = await projets.TypesConstructionAsync();
            var activites = await projets.ActivitesAsync();
            return Results.Ok(new
            {
                types = types.Where(t => t.Actif).Select(t => new { code = t.Code, libelle = t.Libelle }),
                activites = activites.Where(a => a.Actif).Select(a => new { code = a.Code, libelle = a.Libelle }),
                societes = Entites.Labels.Where(x => user.VoitEntite(x.Key)).Select(x => new { code = x.Key, libelle = x.Value }),
                societeParDefaut = Perimetre.SocieteParDefaut(user),
                ingenieurs = ServiceDemandesDevis.PeutDecider(user)
                    ? (await utilisateurs.ParQualiteAsync(Droits.QualiteIngenieur)).OrderBy(u => u.Nom).Select(u => new { id = u.Id, nom = u.Nom }).ToList()
                    : [],
            });
        });

        // Clients et prospects que la personne peut viser : ceux de son périmètre (portefeuille pour un technico-commercial).
        g.MapGet("/clients", async (string? q, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var requete = perimetre.Fiches(user).AsNoTracking().Where(f => !f.Archive);
            if (Net(q) is { } texte) requete = requete.Where(f => EF.Functions.ILike(f.RaisonSociale, $"%{texte}%"));
            var fiches = await requete.OrderBy(f => f.RaisonSociale).Take(20)
                .Select(f => new { id = f.Id, nom = f.RaisonSociale, statut = f.Statut, ville = f.Ville, rattache = f.PartenaireId != null }).ToListAsync();
            return Results.Ok(fiches);
        });

        g.MapPost("/estimation", async (SaisieEstimation s, ServiceDemandesDevis service) =>
        {
            if (s.Surface is not > 0 || string.IsNullOrWhiteSpace(s.TypeConstruction) || s.Activites is not { Count: > 0 })
                return Results.Ok(new { disponible = false, activites = Array.Empty<object>(), montantHT = (decimal?)null, montantTTC = (decimal?)null, devis = 0 });
            return Results.Ok(VueEstimation(await service.EstimerAsync(s.Surface.Value, s.TypeConstruction.Trim(), s.Activites.Distinct().ToList())));
        });

        // ---------- Création

        g.MapPost("/", async (SaisieDemande s, CommercialDbContext db, Perimetre perimetre, ServiceDemandesDevis service, NumerotationCommercial numeros,
            IProjetsLookup projets, ServiceAvis avis, IPlanningDemandesDevis planning, ILoggerFactory logs, ClaimsPrincipal user) =>
        {
            if (!ServiceDemandesDevis.PeutCreer(user)) return RefusEntite.Refuser("Votre fonction ne permet pas de créer une demande de devis.");
            var e = new Dictionary<string, string[]>();
            var fiche = s.FicheId is Guid fid ? await perimetre.Fiches(user).FirstOrDefaultAsync(f => f.Id == fid) : null;
            if (fiche is null) e["ficheId"] = ["Choisissez un prospect ou un client de votre périmètre."];
            var types = await projets.TypesConstructionAsync();
            var activites = await projets.ActivitesAsync();
            var type = Net(s.TypeConstruction);
            if (type is null || !types.Any(t => t.Code == type && t.Actif)) e["typeConstruction"] = ["Choisissez un type de construction proposé."];
            if (s.Surface is not > 0 || s.Surface > 10_000_000) e["surface"] = ["La surface estimée est un nombre de m² supérieur à 0."];
            var prestations = (s.Activites ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct().ToList();
            if (prestations.Count == 0) e["activites"] = ["Choisissez au moins un type de prestation."];
            else if (prestations.FirstOrDefault(a => !activites.Any(x => x.Code == a && x.Actif)) is { } inconnue) e["activites"] = [$"Prestation inconnue ou plus proposée : {inconnue}."];
            if (Net(s.Note) is { Length: > 2000 }) e["note"] = ["La note compte 2000 caractères au plus."];
            if (Net(s.Libelle) is { Length: > 200 }) e["libelle"] = ["Le libellé compte 200 caractères au plus."];
            if (Net(s.Ville) is { Length: > 100 }) e["ville"] = ["La ville compte 100 caractères au plus."];
            if (e.Count > 0) return Results.ValidationProblem(e);

            // Affaire liée : du même client, visible de la personne ; sa société s'impose à la demande.
            Affaire? affaire = null;
            if (s.AffaireId is Guid aid)
            {
                affaire = await perimetre.Affaires(user).FirstOrDefaultAsync(a => a.Id == aid);
                if (affaire is null) return Conflit("Affaire introuvable.");
                if (affaire.FicheId != fiche!.Id) return Conflit("Cette affaire est celle d'un autre client.");
                if (affaire.Statut == StatutsAffaire.Ratee) return Conflit("Cette affaire est ratée : rouvrez-la avant de demander un devis.");
            }
            var entite = affaire?.Entite ?? Net(s.Entite) ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (!user.VoitEntite(entite)) return RefusEntite.Refuser("Votre compte est limité à l'autre société.");

            // Commercial : celui de l'affaire, sinon la personne qui crée si elle est commerciale, sinon le titulaire du client chez la société.
            var moi = user.UserId();
            (Guid Id, string Nom) commercial = (moi, user.UserName());
            if (affaire is not null) commercial = (affaire.CommercialId, affaire.CommercialNom);
            else if (!user.AQualite(Droits.QualiteCommercial)
                && await db.Conditions.AsNoTracking().Where(c => c.FicheId == fiche!.Id && c.Entite == entite && c.CommercialId != null)
                    .Select(c => new { c.CommercialId, c.CommercialNom }).FirstOrDefaultAsync() is { } titulaire)
                commercial = (titulaire.CommercialId!.Value, titulaire.CommercialNom ?? "");

            var surface = Math.Round(s.Surface!.Value, 2);
            var d = new DemandeDevis
            {
                Code = await numeros.ProchainAsync(Domain.TypesNumero.DemandeDevis, entite, HeureMaroc.Maintenant.Year), Entite = entite, FicheId = fiche!.Id, AffaireId = affaire?.Id,
                CommercialId = commercial.Id, CommercialNom = commercial.Nom, CreeParId = moi, CreeParNom = user.UserName(),
                Libelle = Net(s.Libelle) ?? affaire?.Projet ?? $"{fiche.RaisonSociale} · {types.First(t => t.Code == type).Libelle}",
                Ville = Net(s.Ville) ?? affaire?.Ville ?? fiche.Ville, TypeConstruction = type!, Surface = surface, Activites = prestations, Note = Net(s.Note),
            };
            if (d.Libelle.Length > 200) d.Libelle = d.Libelle[..200];
            ServiceDemandesDevis.Retenir(d, await service.EstimerAsync(surface, type!, prestations));
            db.DemandesDevis.Add(d);
            if (affaire is not null)
            {
                // Évolution de la demande d'étude (D8) : l'affaire garde la date, l'ingénieur peut toujours y lier un projet.
                affaire.EtudeDemandeeLe = DateTime.UtcNow;
                affaire.UpdatedAt = DateTime.UtcNow;
                AffairesEndpoints.Tracer(db, affaire, user, $"Demande de devis {d.Code} envoyée au chef de projet.");
            }
            await db.SaveChangesAsync();
            // La demande est enregistrée quoi qu'il arrive : une inscription manquée au planning se reprend dans l'heure.
            try { await planning.EnregistrerAsync(PourPlanning(d, fiche.RaisonSociale)); }
            catch (Exception ex) { logs.CreateLogger("Planning").LogWarning(ex, "Demande de devis {Code} non inscrite au planning", d.Code); }
            await avis.AvertirDetenteursAsync(Droits.DemandesDevisDecision, GenresAvis.AValider, $"Demande de devis : {d.Code}",
                $"{fiche.RaisonSociale} · {d.Libelle} · {FormatFr.Nombre(d.Surface)} m² (demandée par {user.UserName()}).", $"/demandes-devis/{d.Id}", d.Entite, user.UserName());
            return Results.Created($"/api/commercial/demandes-devis/{d.Id}", new { id = d.Id, code = d.Code });
        });

        // ---------- Détail

        g.MapGet("/{id:guid}", async (Guid id, CommercialDbContext db, ServiceDemandesDevis service, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var d = await service.Visibles(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var fiche = await db.Fiches.AsNoTracking().Where(f => f.Id == d.FicheId).Select(f => new { f.RaisonSociale, f.Statut, f.PartenaireId }).FirstOrDefaultAsync();
            var affaire = d.AffaireId is Guid aid ? await db.Affaires.AsNoTracking().Where(a => a.Id == aid).Select(a => new { a.Id, a.Code, a.Projet }).FirstOrDefaultAsync() : null;
            var (types, activites) = await LibellesAsync(projets);
            var seuil = await ServiceDemandesDevis.SeuilAsync(db);
            var clients = new Dictionary<Guid, string> { [d.FicheId] = fiche?.RaisonSociale ?? "" };
            return Results.Ok(new
            {
                demande = Ligne(d, clients, types, activites, seuil, DateTime.UtcNow),
                note = d.Note, ficheStatut = fiche?.Statut, rattache = fiche?.PartenaireId is not null, creeParNom = d.CreeParNom,
                affaire = affaire is null ? null : new { id = affaire.Id, code = affaire.Code, projet = affaire.Projet },
                estimation = new
                {
                    disponible = d.EstimationHT is not null, montantHT = d.EstimationHT, montantTTC = d.EstimationTTC, devis = d.EstimationDevis,
                    activites = d.Estimations.Select(x => new { activite = x.Activite, libelle = activites.GetValueOrDefault(x.Activite, x.Activite), @base = x.Base, devis = x.Devis, prixM2 = x.PrixM2, montantHT = x.MontantHT }),
                },
                decision = new
                {
                    decideLe = d.DecideLe, decideParNom = d.DecideParNom, motif = d.MotifAnnulation, activiteProjet = d.ActiviteProjet,
                    ingenieurDevis = d.IngenieurDevisNom, ingenieurExecution = d.IngenieurExecutionNom,
                    projetId = d.ProjetId, projetCode = d.ProjetCode, devisId = d.DevisId, devisNumero = d.DevisNumero,
                },
                droits = new
                {
                    decider = ServiceDemandesDevis.PeutDecider(user) && d.Statut == StatutsDemandeDevis.EnAttente,
                    plans = d.Statut == StatutsDemandeDevis.EnAttente,
                },
            });
        });

        // ---------- Décision du chef de projet

        g.MapPost("/{id:guid}/valider", async (Guid id, SaisieValidation s, HttpContext http, CommercialDbContext db, ServiceDemandesDevis service, Rattachement rattachement,
            IProjetsCreation creation, IDevisCreation creationDevis, IProjetsLookup projets, IUtilisateursLookup utilisateurs, IFichiersContenu fichiers, ServiceAvis avis,
            IPlanningDemandesDevis planning, ClaimsPrincipal user) =>
        {
            if (!ServiceDemandesDevis.PeutDecider(user)) return RefusEntite.Refuser("Votre fonction ne permet pas de décider des demandes de devis.");
            await using var verrou = await VerrouDemandeDevis.PrendreAsync(db, id);
            if (verrou is null) return Conflit(DecisionEnCours);
            var d = await service.Visibles(user).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Statut != StatutsDemandeDevis.EnAttente) return Conflit($"Cette demande est déjà {Libelle(d.Statut).ToLowerInvariant()}.");
            var ingenieurs = (await utilisateurs.ParQualiteAsync(Droits.QualiteIngenieur)).ToDictionary(u => u.Id);
            var e = new Dictionary<string, string[]>();
            if (s.IngenieurDevisId is not Guid idDevis) e["ingenieurDevisId"] = ["Choisissez l'ingénieur du devis."];
            else if (!ingenieurs.ContainsKey(idDevis)) e["ingenieurDevisId"] = ["Ingénieur introuvable ou inactif."];
            if (s.IngenieurExecutionId is Guid idExe && !ingenieurs.ContainsKey(idExe)) e["ingenieurExecutionId"] = ["Ingénieur introuvable ou inactif."];
            var activite = Net(s.Activite) ?? d.ActiviteProjet ?? d.Activites.FirstOrDefault();
            if (activite is null || !d.Activites.Contains(activite)) e["activite"] = ["L'activité du projet est l'une des prestations de la demande."];
            if (e.Count > 0) return Results.ValidationProblem(e);
            var ingDevis = ingenieurs[s.IngenieurDevisId!.Value];
            var ingExe = s.IngenieurExecutionId is Guid ie ? ingenieurs[ie] : null;

            // 1. Client : un prospect non rattaché devient un partenaire de PROGIX (règle du rattachement) ; son statut commercial suit D3.
            var fiche = await db.Fiches.FirstAsync(f => f.Id == d.FicheId);
            if (fiche.PartenaireId is null)
            {
                var r = await rattachement.RattacherAsync(fiche, s.PartenaireId, null, s.MalgreDoublons == true, user.UserId(), user.UserName());
                if (r.Refus is not null || r.FicheId is null)
                    return Results.Conflict(new
                    {
                        message = r.Refus ?? "Le prospect n'a pas pu être rattaché.",
                        doublons = r.Doublons.Bloquants.Concat(r.Doublons.Probables).Select(x => new { id = x.Id, nom = x.Nom, type = x.Type, ville = x.Ville, motif = x.Motif }),
                    });
                if (r.FicheId != d.FicheId)
                {
                    d.FicheId = r.FicheId.Value;
                    await db.DemandesDevis.Where(x => x.FicheId == fiche.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.FicheId, r.FicheId.Value));
                }
                fiche = await db.Fiches.FirstAsync(f => f.Id == r.FicheId.Value);
            }
            var clientId = fiche.PartenaireId!.Value;

            // 2. Projet (noté dès sa création : une validation interrompue reprend sans en créer un second).
            if (d.ProjetId is null)
            {
                var (_, libellesActivites) = await LibellesAsync(projets);
                var description = string.Join("\n", new[]
                {
                    $"Demande de devis {d.Code} du {d.CreatedAt:dd/MM/yyyy}, par {d.CommercialNom}.",
                    d.Activites.Count > 1 ? $"Prestations demandées : {string.Join(", ", d.Activites.Select(a => libellesActivites.GetValueOrDefault(a, a)))}." : null,
                    d.Note,
                }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var p = await creation.CreerAsync(new NouveauProjet(d.Entite, d.Libelle, clientId, activite!, d.TypeConstruction, d.Ville, null, description,
                    d.CommercialId, d.Surface, $"Surface estimée ({d.Code})"), user.UserName());
                if (p.Refus is not null || p.Id is null) return Conflit($"Le projet n'a pas pu être créé : {p.Refus}");
                (d.ProjetId, d.ProjetCode, d.ActiviteProjet) = (p.Id, p.Code, activite);
                d.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            var projetId = d.ProjetId!.Value;

            // 3. Ingénieurs, lancés le jour de la validation.
            var jour = HeureMaroc.Aujourdhui;
            if (await creation.AffecterIngenieurAsync(projetId, "ingenieur_devis", ingDevis.Id, jour) is { } refusDevis) return Conflit(refusDevis);
            (d.IngenieurDevisId, d.IngenieurDevisNom) = (ingDevis.Id, ingDevis.Nom);
            if (ingExe is not null)
            {
                if (await creation.AffecterIngenieurAsync(projetId, "ingenieur", ingExe.Id, jour) is { } refusExe) return Conflit(refusExe);
                (d.IngenieurExecutionId, d.IngenieurExecutionNom) = (ingExe.Id, ingExe.Nom);
            }

            // 4. Devis brouillon (il reprend la surface de la zone créée et l'ingénieur du devis du projet).
            if (d.DevisId is null)
            {
                var dv = await creationDevis.CreerBrouillonAsync(projetId, user.UserName());
                if (dv.Refus is not null || dv.Id is null) return Conflit($"Le devis n'a pas pu être ouvert : {dv.Refus}");
                (d.DevisId, d.DevisNumero) = (dv.Id, dv.Numero);
                d.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }

            // 5. Plans du client copiés dans les documents du projet (ceux de la demande restent).
            if (!d.PlansCopies)
            {
                foreach (var f in await fichiers.ListerAsync(FichiersDemandeDevis.Nom, d.Id, null))
                    if (await fichiers.LireAsync(FichiersDemandeDevis.Nom, f.Id) is { } contenu)
                        await fichiers.DeposerAsync("projet", projetId, null, f.Nom, TypeContenu(f.Nom), contenu.Contenu, user);
                d.PlansCopies = true;
            }

            // 6. Planning : projet, ingénieur du devis, date limite d'envoi, « En cours ». Avant la décision elle-même, pour qu'un échec laisse la validation à reprendre.
            await planning.ValiderAsync(PourPlanning(d, fiche.RaisonSociale), projetId, new PersonneAffectee(ingDevis.Id, ingDevis.Nom), s.DateLimite, user.UserName());

            // 7. Lien demande, projet, affaire : le projet se lie à l'affaire (même client, même société), qui se recalcule.
            Affaire? affaire = d.AffaireId is Guid aid ? await db.Affaires.FirstOrDefaultAsync(a => a.Id == aid) : null;
            if (affaire is not null && affaire.FicheId == d.FicheId && affaire.Entite == d.Entite
                && !await db.Liens.AnyAsync(l => l.Type == TypesPiece.Projet && l.CibleId == projetId))
            {
                db.Liens.Add(new LienAffaire { AffaireId = affaire.Id, Type = TypesPiece.Projet, CibleId = projetId, Numero = d.ProjetCode, Libelle = d.Libelle, LiePar = user.UserName() });
                AffairesEndpoints.Tracer(db, affaire, user, $"Demande de devis {d.Code} validée : projet {d.ProjetCode} créé et lié, devis {d.DevisNumero} ouvert.");
            }

            d.Statut = StatutsDemandeDevis.Validee;
            (d.DecideLe, d.DecideParId, d.DecideParNom) = (DateTime.UtcNow, user.UserId(), user.UserName());
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            if (affaire is not null && affaire.Statut != StatutsAffaire.Ratee) await PiecesAffaires.Creer(http.RequestServices).RecalculerAsync([affaire]);

            var client = fiche.RaisonSociale;
            await avis.AvertirAsync([d.CommercialId, d.CreeParId], GenresAvis.Affecte, $"Demande de devis validée : {d.Code}",
                $"{client} · {d.Libelle} : projet {d.ProjetCode} créé, devis {d.DevisNumero} confié à {ingDevis.Nom} (par {user.UserName()}).",
                $"/demandes-devis/{d.Id}", d.Entite, user.UserName());
            await avis.AvertirAsync([ingDevis.Id], GenresAvis.Affecte, $"Devis à établir : {d.ProjetCode}",
                $"{client} · {d.Libelle} · {FormatFr.Nombre(d.Surface)} m² : vous êtes l'ingénieur du devis {d.DevisNumero} (demande {d.Code}).",
                $"/projets/{projetId}#commercial", d.Entite, user.UserName());
            return Results.Ok(new { projetId, projetCode = d.ProjetCode, devisId = d.DevisId, devisNumero = d.DevisNumero });
        });

        g.MapPost("/{id:guid}/annuler", async (Guid id, SaisieAnnulation s, CommercialDbContext db, ServiceDemandesDevis service, ServiceAvis avis, IPlanningDemandesDevis planning, ClaimsPrincipal user) =>
        {
            if (!ServiceDemandesDevis.PeutDecider(user)) return RefusEntite.Refuser("Votre fonction ne permet pas de décider des demandes de devis.");
            await using var verrou = await VerrouDemandeDevis.PrendreAsync(db, id);
            if (verrou is null) return Conflit(DecisionEnCours);
            var d = await service.Visibles(user).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Statut != StatutsDemandeDevis.EnAttente) return Conflit($"Cette demande est déjà {Libelle(d.Statut).ToLowerInvariant()}.");
            var motif = Net(s.Motif);
            if (motif is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["Le motif de l'annulation est obligatoire."] });
            if (motif.Length > 1000) return Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["Le motif compte 1000 caractères au plus."] });
            // Une validation interrompue a pu créer le projet : l'annulation est alors refusée, la validation se reprend.
            if (d.ProjetId is not null) return Conflit($"Le projet {d.ProjetCode} a déjà été créé pour cette demande : terminez la validation.");
            var client = await db.Fiches.AsNoTracking().Where(f => f.Id == d.FicheId).Select(f => f.RaisonSociale).FirstOrDefaultAsync() ?? "";
            await planning.AnnulerAsync(PourPlanning(d, client), motif, user.UserName());
            d.Statut = StatutsDemandeDevis.Annulee;
            (d.DecideLe, d.DecideParId, d.DecideParNom, d.MotifAnnulation) = (DateTime.UtcNow, user.UserId(), user.UserName(), motif);
            d.UpdatedAt = DateTime.UtcNow;
            if (d.AffaireId is Guid aid && await db.Affaires.FirstOrDefaultAsync(a => a.Id == aid) is { } affaire)
                AffairesEndpoints.Tracer(db, affaire, user, $"Demande de devis {d.Code} annulée : {motif}");
            await db.SaveChangesAsync();
            await avis.AvertirAsync([d.CommercialId, d.CreeParId], GenresAvis.Alerte, $"Demande de devis annulée : {d.Code}",
                $"{client} · {d.Libelle} : {motif} (par {user.UserName()}).", $"/demandes-devis/{d.Id}", d.Entite, user.UserName());
            return Results.NoContent();
        });

        // ---------- Seuil d'alerte de réponse (paramètre du chef de projet)

        g.MapGet("/parametres", async (CommercialDbContext db, ClaimsPrincipal user) =>
            Results.Ok(new { jours = await ServiceDemandesDevis.SeuilAsync(db), parDefaut = DelaisDemandes.SeuilParDefaut, modifiable = ServiceDemandesDevis.PeutDecider(user) }));

        g.MapPut("/parametres", async (SaisieSeuil s, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            if (!ServiceDemandesDevis.PeutDecider(user)) return RefusEntite.Refuser("Le seuil se règle par qui décide des demandes de devis.");
            if (s.Jours is not (>= 1 and <= 90)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["jours"] = ["Le seuil est un nombre de jours entre 1 et 90."] });
            var p = await db.Parametres.FirstOrDefaultAsync(x => x.Cle == ClesParametre.JoursReponseDemandeDevis);
            if (p is null) db.Parametres.Add(new ParametreCommercial { Cle = ClesParametre.JoursReponseDemandeDevis, Valeur = s.Jours.Value.ToString() });
            else p.Valeur = s.Jours.Value.ToString();
            await db.SaveChangesAsync();
            return Results.Ok(new { jours = s.Jours.Value, parDefaut = DelaisDemandes.SeuilParDefaut, modifiable = true });
        });
    }

    // ---------- Aides

    private const string DecisionEnCours = "Une autre décision est en cours sur cette demande : rechargez la page dans un instant.";

    private static DemandeDevisPlanning PourPlanning(DemandeDevis d, string client) =>
        new(d.Id, d.Code, d.Entite, d.Libelle, client, d.Ville, d.Note, d.CommercialId, d.CommercialNom, d.CreeParId, d.CreeParNom, d.CreatedAt);

    private static async Task<Dictionary<Guid, string>> NomsClientsAsync(CommercialDbContext db, IEnumerable<Guid> ficheIds)
    {
        var ids = ficheIds.Distinct().ToList();
        return await db.Fiches.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.RaisonSociale);
    }

    private static async Task<(Dictionary<string, string> Types, Dictionary<string, string> Activites)> LibellesAsync(IProjetsLookup projets) =>
        ((await projets.TypesConstructionAsync()).ToDictionary(t => t.Code, t => t.Libelle), (await projets.ActivitesAsync()).ToDictionary(a => a.Code, a => a.Libelle));

    private static object Ligne(DemandeDevis d, IReadOnlyDictionary<Guid, string> clients, IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, string> activites, int seuil, DateTime maintenant) => new
    {
        id = d.Id, code = d.Code, entite = d.Entite, ficheId = d.FicheId, client = clients.GetValueOrDefault(d.FicheId, ""), libelle = d.Libelle, ville = d.Ville,
        typeConstruction = d.TypeConstruction, typeLibelle = types.GetValueOrDefault(d.TypeConstruction, d.TypeConstruction), surface = d.Surface,
        activites = d.Activites.Select(a => new { code = a, libelle = activites.GetValueOrDefault(a, a) }),
        commercialId = d.CommercialId, commercialNom = d.CommercialNom, creeLe = d.CreatedAt, affaireId = d.AffaireId,
        statut = d.Statut, statutLibelle = Libelle(d.Statut), decideLe = d.DecideLe,
        joursAttente = d.Statut == StatutsDemandeDevis.EnAttente ? (int)Math.Floor((maintenant - d.CreatedAt).TotalDays) : (int?)null,
        delaiReponseJours = d.DecideLe is { } le ? Math.Round((decimal)(le - d.CreatedAt).TotalDays, 1) : (decimal?)null,
        enRetard = DelaisDemandes.EnRetard(d.Statut, d.CreatedAt, seuil, maintenant),
        estimationHT = d.EstimationHT, estimationTTC = d.EstimationTTC, estimationDevis = d.EstimationDevis,
        projetId = d.ProjetId, projetCode = d.ProjetCode, devisId = d.DevisId, devisNumero = d.DevisNumero,
    };

    private static object VueEstimation(Estimation e) => new
    {
        disponible = e.Disponible, montantHT = e.MontantHT, montantTTC = e.MontantTTC, devis = e.Devis,
        activites = e.Activites.Select(a => new { activite = a.Activite, @base = a.Base, devis = a.Devis, prixM2 = a.PrixM2, montantHT = a.MontantHT }),
    };

    private static string TypeContenu(string nom) => Path.GetExtension(nom).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp",
        ".dwg" => "application/acad", ".dxf" => "application/dxf", ".zip" => "application/zip",
        _ => "application/octet-stream",
    };
}
