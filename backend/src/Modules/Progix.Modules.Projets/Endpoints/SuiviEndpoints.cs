using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record RealisationInput(string? Remarque, string? MotDePasse);
public record ValidationInput(string Type);
public record DeverrouillageInput(string? Motif);
public record ForcageInput(string? Motif);

/// <summary>Suivi de chantier : les 11 étapes d'une dalle, dans l'ordre strict et sans exception.</summary>
public static class SuiviEndpoints
{
    private static bool Direction(ClaimsPrincipal u) => u.Peut(Droits.EtapeDeverrouillage);
    /// <summary>Forcer une étape (décidé le 2026-12-17) : chef de projet, directeur et responsable administratif d'origine.</summary>
    internal static bool PeutForcer(ClaimsPrincipal u) => u.Peut(Droits.EtapeForcage);
    internal static bool PeutRealiser(ClaimsPrincipal u, Etapes.Definition e) => u.Peut(Droits.Etape(e.Numero));
    // Chaque validation a son rôle : technique = chef de projet, administrative = responsable administratif, chantier = responsable des chantiers.
    // Le directeur peut donner toutes les validations.
    private static bool PeutValiderTechnique(ClaimsPrincipal u) => u.Peut(Droits.ValidationTechnique);
    private static bool PeutValiderChantier(ClaimsPrincipal u) => u.Peut(Droits.ValidationChantier);
    private static bool PeutValiderAdministratif(ClaimsPrincipal u) => u.Peut(Droits.ValidationAdministrative);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/dalles/{did:guid}/etapes").WithTags("Suivi de chantier").RequireAuthorization();

        g.MapGet("/", async (Guid id, Guid did, ProjetsDbContext db, ClaimsPrincipal user, IEncoursProjet encours) =>
        {
            var (projet, dalle) = await Charger(db, id, did, suivi: false);
            return projet is null || dalle is null ? Results.NotFound() : Results.Ok(await Vue(db, projet, dalle, user, encours));
        });

        g.MapPost("/{n:int}/realiser", (Guid id, Guid did, int n, RealisationInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours, INotificationsDirection notifications, ILoggerFactory logs) =>
            RealiserAsync(id, did, n, input, db, fichiers, user, contrats, encours, notifications, logs));

        g.MapPost("/{n:int}/valider", async (Guid id, Guid did, int n, ValidationInput input, ProjetsDbContext db, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours) =>
        {
            var (projet, dalle) = await Charger(db, id, did, suivi: true);
            if (projet is null || dalle is null) return Results.NotFound();
            if (Refus(projet) is { } refus) return ProjetsEndpoints.Conflit(refus);
            var e = await db.Etapes.FirstOrDefaultAsync(x => x.DalleId == did && x.Numero == n);
            if (n < 1 || n > Etapes.Total || !Etapes.Get(n).DoubleValidation || n != dalle.EtapesFaites + 1 || (e is null && !Etapes.Get(n).ValidationAvant))
                return ProjetsEndpoints.Conflit("Cette étape n'attend pas de validation.");
            if (e is null) db.Etapes.Add(e = new EtapeDalle { DalleId = did, Numero = n });
            if (input.Type == "technique")
            {
                if (!PeutValiderTechnique(user)) return Results.Forbid();
                e.ValidationTechniquePar ??= user.UserName();
                e.ValidationTechniqueLe ??= DateTime.UtcNow;
            }
            else if (input.Type == "administrative")
            {
                if (!PeutValiderAdministratif(user)) return Results.Forbid();
                e.ValidationAdministrativePar ??= user.UserName();
                e.ValidationAdministrativeLe ??= DateTime.UtcNow;
            }
            else if (input.Type == "chantier" && Etapes.Get(n).ValidationChantier)
            {
                if (!PeutValiderChantier(user)) return Results.Forbid();
                e.ValidationChantierPar ??= user.UserName();
                e.ValidationChantierLe ??= DateTime.UtcNow;
            }
            else return Results.NotFound();
            if (e.Terminee) dalle.EtapesFaites = n;
            await db.SaveChangesAsync();
            await MajStatut(db, contrats, projet);
            return Results.Ok(await Vue(db, projet, dalle, user, encours));
        });

        MapForcage(g, app);

        // Déverrouillage : le directeur ou le chef de projet rouvre la dernière étape réalisée, avec un motif.
        g.MapPost("/{n:int}/deverrouiller", async (Guid id, Guid did, int n, DeverrouillageInput input, ProjetsDbContext db, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours, IStockPostTension stock) =>
        {
            if (!Direction(user)) return Results.Forbid();
            var (projet, dalle) = await Charger(db, id, did, suivi: true);
            if (projet is null || dalle is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (string.IsNullOrWhiteSpace(input.Motif))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["Le motif est obligatoire."] });
            var derniere = await db.Etapes.Where(x => x.DalleId == did).OrderByDescending(x => x.Numero).FirstOrDefaultAsync();
            if (derniere is null || derniere.Numero != n) return ProjetsEndpoints.Conflit("Seule la dernière étape réalisée peut être déverrouillée.");
            if (n < Etapes.ValidationBct && await db.EnvoisBct.AsNoTracking().FirstOrDefaultAsync(x => x.DalleId == did && x.Reponse == null && x.AnnuleLe == null) is { } parti)
                return ProjetsEndpoints.Conflit(CircuitPlansBct.PlansPartis(parti));
            // Déverrouiller la commande usine la ramène avant validation : son suivi logistique repart de zéro.
            if (n == Etapes.CommandeUsine && await db.CommandesUsine.AnyAsync(c => c.DalleId == did && c.Numero > 1 && c.AnnuleeLe == null))
                return ProjetsEndpoints.Conflit("Des commandes complémentaires existent : annulez-les avant de déverrouiller la commande usine.");
            if (n == Etapes.CommandeUsine && await db.CommandesUsine.FirstOrDefaultAsync(c => c.DalleId == did && c.Numero == 1) is { } commande)
            {
                commande.FabricationLe = commande.LivreeLe = commande.RecueLe = null;
                // Une commande déjà envoyée rend son stock.
                if (await StockCommandes.SynchroniserAsync(db, stock, commande, $"Étape Commande usine déverrouillée : {input.Motif.Trim()}", user.UserName()) is { } refusStock)
                    return ProjetsEndpoints.Conflit(refusStock);
            }
            db.Etapes.Remove(derniere);
            db.EtapeTraces.Add(new EtapeTrace { DalleId = did, Numero = n, Motif = input.Motif.Trim(), Par = user.UserName(), Nature = EtapeTrace.Deverrouillage });
            dalle.EtapesFaites = n - 1;
            await db.SaveChangesAsync();
            await MajStatut(db, contrats, projet);
            return Results.Ok(await Vue(db, projet, dalle, user, encours));
        });
    }

    /// <summary>Réalise l'étape n d'une dalle, depuis son suivi ou depuis le menu Logistique (réception du coffrage) : mêmes règles, même trace.</summary>
    internal static async Task<IResult> RealiserAsync(Guid id, Guid did, int n, RealisationInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours, INotificationsDirection notifications, ILoggerFactory logs)
    {
        var (projet, dalle) = await Charger(db, id, did, suivi: true);
        if (projet is null || dalle is null) return Results.NotFound();
        if (Refus(projet) is { } refus) return ProjetsEndpoints.Conflit(refus);
        if (n != dalle.EtapesFaites + 1) return ProjetsEndpoints.Conflit("Les étapes se réalisent dans l'ordre : terminez d'abord l'étape en cours.");
        // Étape 2 (décidé le 2026-12-22) : elle se fait par la réponse du bureau de contrôle, jamais à la main.
        if (n == Etapes.ValidationBct) return ProjetsEndpoints.Conflit(CircuitPlansBct.EtapeParReponse);
        var def = Etapes.Get(n);
        if (!PeutRealiser(user, def)) return Results.Forbid();
        if (n == 1 && await VersionsEndpoints.ManqueAsync(db, fichiers, did) is { } manque) return ProjetsEndpoints.Conflit(manque);
        if (FichiersPhotos.EtapesAvecPhoto.Contains(n) && !(await fichiers.CategoriesAsync(FichiersPhotos.Nom, did)).Contains(n.ToString()))
            return ProjetsEndpoints.Conflit("Ajoutez au moins une photo avant de valider cette étape.");
        if (n == FichiersRapport.NumeroEtape)
        {
            if (!await db.ProjetPartenaires.AnyAsync(x => x.ProjetId == id && x.Role == "laboratoire"))
                return ProjetsEndpoints.Conflit("Le laboratoire du projet est requis : ajoutez-le dans les partenaires du projet.");
            if (await RapportsEcrasementEndpoints.RefusAsync(db, fichiers, did) is { } rapport) return ProjetsEndpoints.Conflit(rapport);
        }
        if (n == AutoControleEndpoints.Etape && await AutoControleEndpoints.RefusAsync(db, did) is { } ficheIncomplete) return ProjetsEndpoints.Conflit(ficheIncomplete);
        var remarque = string.IsNullOrWhiteSpace(input.Remarque) ? null : input.Remarque.Trim();
        if (n == Etapes.MiseEnTension && await TensionEndpoints.RefusAsync(db, did, remarque) is { } horsTolerance) return ProjetsEndpoints.Conflit(horsTolerance);

        if (n == Etapes.CommandeUsine && !await db.CommandesUsine.AnyAsync(c => c.DalleId == did && c.NbCables > 0))
            return ProjetsEndpoints.Conflit("Saisissez les câbles de la commande usine avant de la soumettre à validation.");
        if (n == Etapes.CommandeUsine && !await db.CommandesUsine.AnyAsync(c => c.DalleId == did && c.Surface > 0))
            return ProjetsEndpoints.Conflit("Saisissez la surface totale de la commande usine avant de la soumettre à validation : elle sera reprise sur le bon de livraison et la facture.");
        if (n == Etapes.Injection)
        {
            if (await InjectionEndpoints.RefusAsync(db, did) is { } incomplet) return ProjetsEndpoints.Conflit(incomplet);
            // Valider l'étape signe la fiche d'injection au nom de l'exécutant connecté.
            await InjectionEndpoints.SignerAsync(db, did, user.UserName());
        }

        var e = await db.Etapes.FirstOrDefaultAsync(x => x.DalleId == did && x.Numero == n);
        if (e?.FaitLe != null) return ProjetsEndpoints.Conflit("Cette étape est déjà réalisée et attend ses validations.");
        if (def.ValidationAvant && e?.Validee != true)
            return ProjetsEndpoints.Conflit(def.ValidationChantier ? "Les validations technique, administrative et du responsable des chantiers sont requises avant la saisie." : "La validation technique et la validation administrative sont requises avant la saisie.");
        if (e is null) db.Etapes.Add(e = new EtapeDalle { DalleId = did, Numero = n });
        e.FaitPar = user.UserName();
        e.FaitLe = DateTime.UtcNow;
        e.Remarque = remarque;
        if (e.Terminee) dalle.EtapesFaites = n;
        if (n == 1) await ExecutionEndpoints.TerminerAvecEtapeAsync(db, dalle, user.UserName());
        await db.SaveChangesAsync();
        await MajStatut(db, contrats, projet);
        if (e.Terminee && n is 6 or Etapes.MiseEnTension or Etapes.Injection)
            await PrevenirDirectionAsync(db, notifications, logs, projet, dalle, def, e);
        return Results.Ok(await Vue(db, projet, dalle, user, encours));
    }

    /// <summary>
    /// Forçage (décidé le 2026-12-17) : l'étape en cours de la dalle passe sans ses préalables (photos, fiches, rapport, commande, validations).
    /// Motif obligatoire ; qui, quand, étape et motif sont tracés dans l'historique de l'étape et notés dans la messagerie du projet.
    /// Le démarrage forcé du projet ouvre le suivi d'un projet encore « Créé ».
    /// </summary>
    private static void MapForcage(RouteGroupBuilder g, IEndpointRouteBuilder app)
    {
        g.MapPost("/{n:int}/forcer", async (Guid id, Guid did, int n, ForcageInput input, ProjetsDbContext db, ClaimsPrincipal user, IContratsProjet contrats, IEncoursProjet encours) =>
        {
            if (!PeutForcer(user)) return Results.Forbid();
            var (projet, dalle) = await Charger(db, id, did, suivi: true);
            if (projet is null || dalle is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (projet.Bloque) return ProjetsEndpoints.Conflit("Projet bloqué : les étapes de chantier sont suspendues.");
            if (projet.Statut == StatutsProjet.Cree) return ProjetsEndpoints.Conflit("Le suivi de chantier commence après la validation d'un devis : forcez d'abord le démarrage du projet.");
            if (ForcageEtape.Refus(n, dalle.EtapesFaites, input.Motif) is { } refus) return ProjetsEndpoints.Conflit(refus);
            var motif = input.Motif!.Trim();
            var e = await db.Etapes.FirstOrDefaultAsync(x => x.DalleId == did && x.Numero == n);
            if (e is null) db.Etapes.Add(e = new EtapeDalle { DalleId = did, Numero = n });
            ForcageEtape.Forcer(e, user.UserName(), motif, DateTime.UtcNow);
            dalle.EtapesFaites = n;
            dalle.UpdatedAt = DateTime.UtcNow;
            db.EtapeTraces.Add(new EtapeTrace { DalleId = did, Numero = n, Motif = motif, Par = user.UserName(), Nature = EtapeTrace.Forcage });
            db.Remarques.Add(new Remarque
            {
                ProjetId = projet.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Étape {n} « {Etapes.Get(n).Label} » forcée sur {dalle.Citer(projet.Code)}. Motif : {motif}",
            });
            await db.SaveChangesAsync();
            await MajStatut(db, contrats, projet);
            return Results.Ok(await Vue(db, projet, dalle, user, encours));
        });

        app.MapPost("/api/projets/{id:guid}/forcer-demarrage", async (Guid id, ForcageInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!PeutForcer(user)) return Results.Forbid();
            var projet = await db.Projets.FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return ProjetsEndpoints.Conflit("Le motif est obligatoire pour forcer le démarrage du projet.");
            if (input.Motif.Trim().Length > ForcageEtape.MotifMax) return ProjetsEndpoints.Conflit($"Le motif ne dépasse pas {ForcageEtape.MotifMax} caractères.");
            if (projet.Statut != StatutsProjet.Cree) return ProjetsEndpoints.Conflit("Le projet est déjà démarré.");
            var motif = input.Motif.Trim();
            projet.Statut = StatutsProjet.EnEtude;
            projet.DemarrageForceLe = DateTime.UtcNow; projet.DemarrageForcePar = user.UserName(); projet.DemarrageForceMotif = motif;
            projet.UpdatedAt = DateTime.UtcNow;
            db.Remarques.Add(new Remarque
            {
                ProjetId = projet.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(), Systeme = true,
                Texte = $"Démarrage du projet {projet.Code} forcé sans devis validé. Motif : {motif}",
            });
            await db.SaveChangesAsync();
            return Results.Ok(new { statut = projet.Statut, demarrageForceLe = projet.DemarrageForceLe, demarrageForcePar = projet.DemarrageForcePar, demarrageForceMotif = projet.DemarrageForceMotif });
        }).WithTags("Suivi de chantier").RequireAuthorization();
    }

    private static async Task<(Projet?, Dalle?)> Charger(ProjetsDbContext db, Guid id, Guid did, bool suivi)
    {
        var projet = suivi ? await db.Projets.FirstOrDefaultAsync(p => p.Id == id) : await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        var dalle = suivi ? await db.Dalles.FirstOrDefaultAsync(d => d.Id == did && d.ProjetId == id)
            : await db.Dalles.AsNoTracking().FirstOrDefaultAsync(d => d.Id == did && d.ProjetId == id);
        return (projet, dalle);
    }

    internal static string? Refus(Projet p) =>
        p.Supprime ? "Un projet supprimé est en lecture seule."
        : p.Bloque ? "Projet bloqué : les étapes de chantier sont suspendues."
        : p.Statut == StatutsProjet.Cree ? "Le suivi de chantier commence après la validation d'un devis."
        : null;

    /// <summary>
    /// Statut du projet après une étape : en réalisation avec un contrat non annulé ou dès la réception d'un coffrage, terminé quand toutes ses dalles
    /// sont réalisées. Un projet « Créé » ne démarre pas par une étape : le suivi y est fermé.
    /// </summary>
    internal static async Task MajStatut(ProjetsDbContext db, IContratsProjet contrats, Projet projet)
    {
        if (projet.Statut == StatutsProjet.Cree) return;
        var faites = await db.Dalles.Where(d => d.ProjetId == projet.Id).Select(d => d.EtapesFaites).ToListAsync();
        var statut = StatutsProjet.Calculer(demarre: true, await contrats.ActifAsync(projet.Id), faites);
        if (statut == projet.Statut) return;
        projet.Statut = statut;
        projet.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Réception de dalle, mise en tension et injection : un courriel part aux directeurs. Un échec d'envoi ne bloque pas l'étape.</summary>
    private static async Task PrevenirDirectionAsync(ProjetsDbContext db, INotificationsDirection notifications, ILoggerFactory logs, Projet projet, Dalle dalle, Etapes.Definition def, EtapeDalle e)
    {
        var reference = $"{projet.Code}-{dalle.Suffixe}";
        try
        {
            var lignes = new List<KeyValuePair<string, string>>
            {
                new("Projet", $"{projet.Code} · {projet.Libelle}"), new("Dalle", reference), new("Étape", $"{def.Numero} · {def.Label}"),
                new("Réalisée par", $"{e.FaitPar}, le {HeureMaroc.Locale(e.FaitLe!.Value):dd/MM/yyyy à HH:mm}"),
            };
            if (def.Numero == Etapes.MiseEnTension)
            {
                var s = TensionEndpoints.Calculer(await db.MesuresTension.AsNoTracking().Where(m => m.DalleId == dalle.Id).ToListAsync());
                lignes.Add(new("Allongements", s.Ecart is null ? "non calculés"
                    : $"écart du groupe {s.Ecart:+0.0;-0.0} %, {(s.Conforme == true && s.HorsTolerance == 0 ? "conforme" : $"{s.HorsTolerance} tendon(s) hors tolérance")}"));
            }
            if (!string.IsNullOrWhiteSpace(e.Remarque)) lignes.Add(new("Remarque", e.Remarque));
            await notifications.SignalerAsync($"{def.Label} réalisée · {reference}", $"{def.Label} réalisée sur la dalle {reference}", lignes, LiensProjet.Dalle(projet.Id, dalle.Id, def.Numero));
        }
        catch (Exception ex)
        {
            logs.CreateLogger("Notifications").LogWarning(ex, "Courriel aux directeurs non préparé pour la dalle {Dalle}", reference);
        }
    }

    private static async Task<object> Vue(ProjetsDbContext db, Projet projet, Dalle dalle, ClaimsPrincipal user, IEncoursProjet encours)
    {
        var faites = await db.Etapes.AsNoTracking().Where(e => e.DalleId == dalle.Id).ToListAsync();
        var traces = await db.EtapeTraces.AsNoTracking().Where(t => t.DalleId == dalle.Id).OrderByDescending(t => t.CreatedAt).ToListAsync();
        var refus = Refus(projet);
        var courante = dalle.EtapesFaites + 1;
        var derniere = faites.Count == 0 ? 0 : faites.Max(e => e.Numero);
        var laboratoire = await db.ProjetPartenaires.AnyAsync(x => x.ProjetId == projet.Id && x.Role == "laboratoire");
        // Rappel avant l'injection : il informe, il ne bloque pas. Les montants ne vont qu'aux rôles qui les voient.
        object? rappelPaiement = null;
        if (dalle.EtapesFaites is >= 8 and < 10 && await encours.EncoursAsync(projet.Id) is { Factures: > 0 } du)
        {
            var montants = user.Peut(Droits.Montants);
            rappelPaiement = new { factures = du.Factures, echues = du.Echues, reste = montants ? du.Reste : (decimal?)null, resteEchu = montants ? du.ResteEchu : (decimal?)null };
        }
        return new
        {
            rappelPaiement,
            dalle = DallesEndpoints.Dto(dalle, projet.Code),
            statutProjet = projet.Statut,
            peutForcerDemarrage = projet.Statut == StatutsProjet.Cree && !projet.Supprime && PeutForcer(user),
            demarrageForce = projet.DemarrageForceLe is null ? null : new { le = projet.DemarrageForceLe, par = projet.DemarrageForcePar, motif = projet.DemarrageForceMotif },
            suspendu = refus,
            laboratoire,
            etapes = Etapes.All.Select(def =>
            {
                var e = faites.FirstOrDefault(x => x.Numero == def.Numero);
                var attente = def.DoubleValidation && (def.ValidationAvant ? e?.Validee != true : e is not null && !e.Validee);
                var pretASaisir = def.ValidationAvant ? e?.Validee == true && e.FaitLe == null : e is null;
                var ouvert = refus is null && def.Numero == courante;
                return new
                {
                    numero = def.Numero, label = def.Label, doubleValidation = def.DoubleValidation, validationAvant = def.ValidationAvant, validationChantier = def.ValidationChantier,
                    validationChantierPar = e?.ValidationChantierPar, validationChantierLe = e?.ValidationChantierLe,
                    peutValiderChantier = ouvert && attente && def.ValidationChantier && e?.ValidationChantierLe is null && PeutValiderChantier(user),
                    etat = e?.Terminee == true ? "terminee" : def.Numero != courante ? "a_venir" : attente ? "validation" : "courante",
                    faitPar = e?.FaitPar, faitLe = e?.FaitLe, remarque = e?.Remarque,
                    validationTechniquePar = e?.ValidationTechniquePar, validationTechniqueLe = e?.ValidationTechniqueLe,
                    validationAdministrativePar = e?.ValidationAdministrativePar, validationAdministrativeLe = e?.ValidationAdministrativeLe,
                    peutRealiser = ouvert && pretASaisir && def.Numero != Etapes.ValidationBct && PeutRealiser(user, def),
                    peutValiderTechnique = ouvert && attente && e?.ValidationTechniqueLe is null && PeutValiderTechnique(user),
                    peutValiderAdministratif = ouvert && attente && e?.ValidationAdministrativeLe is null && PeutValiderAdministratif(user),
                    peutDeverrouiller = !projet.Supprime && e is not null && def.Numero == derniere && Direction(user),
                    // Forçage (2026-12-17) : l'étape en cours, sur un projet démarré, non bloqué, par qui a le droit.
                    peutForcer = !projet.Supprime && !projet.Bloque && projet.Statut != StatutsProjet.Cree && def.Numero == courante && e?.Terminee != true && PeutForcer(user),
                    forcee = e?.Forcee == true, forceePar = e?.ForceePar, forceeLe = e?.ForceeLe, motifForcage = e?.MotifForcage,
                    deverrouillages = traces.Where(t => t.Numero == def.Numero && t.Nature != EtapeTrace.Forcage).Select(t => new { motif = t.Motif, par = t.Par, date = t.CreatedAt }),
                    // Historique de l'étape : déverrouillages et forçages, du plus récent au plus ancien.
                    historique = traces.Where(t => t.Numero == def.Numero).Select(t => new { nature = t.Nature, motif = t.Motif, par = t.Par, date = t.CreatedAt }),
                };
            }),
        };
    }
}
