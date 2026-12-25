using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record EnvoiBctInput(Guid BordereauId, DateOnly? Date);
public record ResultatBctInput(Guid EnvoiId, bool Valide, string? Motif);
/// <param name="RapportId">Fichier du rapport, déposé sur l'un des envois.</param>
/// <param name="Resultats">Un résultat par dalle ; plusieurs seulement pour des dalles d'un même bordereau.</param>
public record ReponseBctInput(Guid? RapportId, DateOnly? Date, List<ResultatBctInput>? Resultats);
public record AnnulationEnvoiInput(string? Motif);

/// <summary>
/// Circuit du bureau de contrôle technique (décidé le 2026-12-22) : le bordereau signé, son envoi déclaré, puis la réponse avec son rapport,
/// autant de fois que nécessaire jusqu'à la validation, qui fait l'étape 2.
/// </summary>
public static class EnvoisBctEndpoints
{
    private static DateOnly Aujourdhui => HeureMaroc.Aujourdhui;

    private static IResult Interdit(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/envois-bct").WithTags("Exécution").RequireAuthorization();

        // « Envoyé au bureau de contrôle » : un envoi par dalle du bordereau, toutes ou aucune. L'étape 1 est faite au passage si elle ne l'est pas.
        g.MapPost("/", async (Guid id, EnvoiBctInput input, ProjetsDbContext db, CircuitBct circuit, IBordereauxBct bordereaux, IFichiersLookup fichiers, IContratsProjet contrats, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.FirstOrDefaultAsync(p => p.Id == id);
            var b = await bordereaux.TrouverAsync(input.BordereauId);
            if (projet is null || b is null || b.ProjetId != id) return Results.NotFound();
            var ids = b.Plans.Select(p => p.DalleId).Distinct().ToList();
            if (await circuit.RefusDroitAsync(user, ids) is { } droit) return Interdit(droit);
            if (SuiviEndpoints.Refus(projet) is { } suspendu) return ProjetsEndpoints.Conflit(suspendu);
            if (projet.Activite != Activites.PostTension) return ProjetsEndpoints.Conflit("Ce projet suit les étapes de son activité : l'envoi au bureau de contrôle ne se déclare que pour la post-tension.");
            if (b.Annule) return ProjetsEndpoints.Conflit("Ce bordereau est annulé.");
            if (!b.Signe) return ProjetsEndpoints.Conflit("Signez le bordereau avant de déclarer son envoi.");
            if (ids.Count == 0) return ProjetsEndpoints.Conflit("Ce bordereau ne porte aucune dalle : son envoi ne se déclare pas.");
            if (CircuitPlansBct.RefusDateEnvoi(input.Date, b.Date, Aujourdhui) is { } date) return ProjetsEndpoints.Conflit(date);

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.VerrouillerDallesAsync(ids);
            var dalles = await db.Dalles.Where(d => ids.Contains(d.Id) && d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            if (dalles.Count < ids.Count) return ProjetsEndpoints.Conflit("Une dalle de ce bordereau n'est plus dans ce projet : générez un nouveau bordereau.");
            var envois = await db.EnvoisBct.Where(e => ids.Contains(e.DalleId)).ToListAsync();
            var plans = await DossierPlans.ChargerAsync(db, fichiers, dalles);
            var ingenieur = await db.Affectations.AnyAsync(a => a.ProjetId == id && a.Fonction == Fonctions.Ingenieur && a.Fin == null);
            var refus = new List<string>();
            foreach (var d in dalles)
            {
                var siens = envois.Where(e => e.DalleId == d.Id).ToList();
                var motif = CircuitPlansBct.RefusBordereau(d.EtapesFaites, siens.FirstOrDefault(e => e.EnAttente))
                    ?? (siens.Any(e => e.AnnuleLe is null && e.BordereauId == b.Id) ? "ce bordereau a déjà servi à un envoi, générez-en un nouveau" : null)
                    ?? (b.Plans.First(p => p.DalleId == d.Id).Lettre != d.Version ? $"ses plans sont passés à la version {d.Version} depuis ce bordereau, générez-en un nouveau" : null)
                    ?? await TerminerPlansAsync(db, fichiers, d, user.UserName())
                    // Rien ne part sans l'accord de l'ingénieur d'exécution (2026-12-24), quel que soit celui qui envoie.
                    ?? SituationPlans.RefusEnvoi(plans.Situation(d.Id), d.Version, ingenieur);
                if (motif is not null) refus.Add($"{d.Citer(projet.Code)} : {motif.TrimEnd('.')}.");
                else db.EnvoisBct.Add(new EnvoiBct
                {
                    DalleId = d.Id, Numero = siens.Select(e => e.Numero).DefaultIfEmpty(0).Max() + 1, BordereauId = b.Id, Lettre = d.Version, EnvoyeLe = input.Date!.Value, DeclarePar = user.UserName(),
                });
            }
            if (refus.Count > 0) return ProjetsEndpoints.Conflit($"Envoi non déclaré. {string.Join(" ", refus)}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await SuiviEndpoints.MajStatut(db, contrats, projet);
            return Results.Ok(new { envois = dalles.Count });
        });

        // « Réponse du bureau de contrôle » : rapport obligatoire, validé ou non dalle par dalle. Validé : l'étape 2 est faite et les plans figés.
        g.MapPost("/reponse", async (Guid id, ReponseBctInput input, ProjetsDbContext db, CircuitBct circuit, IFichiersContenu contenu, IFichiersLookup fichiers, IContratsProjet contrats, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            var resultats = input.Resultats ?? [];
            var envoiIds = resultats.Select(r => r.EnvoiId).Distinct().ToList();
            if (envoiIds.Count == 0 || envoiIds.Count != resultats.Count) return ProjetsEndpoints.Conflit("Donnez le résultat d'au moins une dalle, une seule fois par dalle.");

            await using var tx = await db.Database.BeginTransactionAsync();
            var ids = await db.EnvoisBct.Where(e => envoiIds.Contains(e.Id)).Select(e => e.DalleId).ToListAsync();
            await db.VerrouillerDallesAsync(ids);
            var envois = await db.EnvoisBct.Where(e => envoiIds.Contains(e.Id)).ToListAsync();
            var dalles = await db.Dalles.Where(d => ids.Contains(d.Id) && d.ProjetId == id).ToDictionaryAsync(d => d.Id);
            if (envois.Count < envoiIds.Count || envois.Any(e => !dalles.ContainsKey(e.DalleId))) return Results.NotFound();
            var droits = await circuit.DroitsAsync(user, ids);
            if (!ids.All(droits.Repondre)) return Interdit(DroitsBct.RefusReponse);
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (resultats.Any(r => r.Valide) && SuiviEndpoints.Refus(projet) is { } suspendu) return ProjetsEndpoints.Conflit(suspendu);
            if (envois.Count > 1 && (envois[0].BordereauId is null || envois.Any(e => e.BordereauId != envois[0].BordereauId)))
                return ProjetsEndpoints.Conflit("Une même réponse ne porte que sur les dalles d'un même bordereau.");
            var rapport = false;
            foreach (var e in envoiIds)
                rapport = rapport || (input.RapportId is { } r && (await contenu.ListerAsync(EnvoiBct.ContexteRapport, e, null)).Any(f => f.Id == r));
            if (!rapport) return ProjetsEndpoints.Conflit("Joignez le rapport du bureau de contrôle (PDF ou image).");

            var refus = new List<string>();
            foreach (var r in resultats)
            {
                var e = envois.First(x => x.Id == r.EnvoiId);
                var d = dalles[e.DalleId];
                var motif = CircuitPlansBct.RefusReponse(e, r.Valide, r.Motif, input.Date, Aujourdhui)
                    ?? (r.Valide && d.EtapesFaites < Etapes.ValidationBct ? e.Lettre != d.Version ? $"ses plans sont passés à la version {d.Version} depuis l'envoi" : await TerminerPlansAsync(db, fichiers, d, user.UserName()) : null);
                if (motif is not null) { refus.Add($"{d.Citer(projet.Code)} : {motif}"); continue; }
                e.Reponse = r.Valide ? EnvoiBct.Valide : EnvoiBct.NonValide;
                e.ReponseLe = input.Date; e.RapportId = input.RapportId; e.ReponsePar = user.UserName(); e.ReponseSaisieLe = e.UpdatedAt = DateTime.UtcNow;
                e.Motif = string.IsNullOrWhiteSpace(r.Motif) ? null : r.Motif.Trim();
                d.UpdatedAt = DateTime.UtcNow;
                // Étape 2 déjà passée (forcée pendant l'attente) : la réponse est gardée, l'étape ne bouge pas.
                if (!r.Valide || d.EtapesFaites >= Etapes.ValidationBct) continue;
                db.Etapes.Add(new EtapeDalle
                {
                    DalleId = d.Id, Numero = Etapes.ValidationBct, FaitPar = user.UserName(), FaitLe = DateTime.UtcNow,
                    Remarque = $"Envoi n° {e.Numero} validé par le bureau de contrôle, réponse du {input.Date:dd/MM/yyyy}.",
                });
                d.EtapesFaites = Etapes.ValidationBct;
            }
            if (refus.Count > 0) return ProjetsEndpoints.Conflit($"Réponse non enregistrée. {string.Join(" ", refus)}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await SuiviEndpoints.MajStatut(db, contrats, projet);
            return Results.Ok(new { reponses = resultats.Count });
        });

        // Envoi déclaré par erreur : annulé avec son motif tant qu'il attend la réponse. Le bordereau, lui, peut resservir.
        g.MapPost("/{eid:guid}/annuler", async (Guid id, Guid eid, AnnulationEnvoiInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!PeutAnnuler(user)) return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync();
            var dalleId = await db.EnvoisBct.Where(x => x.Id == eid).Select(x => x.DalleId).FirstOrDefaultAsync();
            await db.VerrouillerDallesAsync([dalleId]);
            var e = await db.EnvoisBct.FirstOrDefaultAsync(x => x.Id == eid);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == dalleId && x.ProjetId == id);
            if (e is null || d is null) return Results.NotFound();
            if (await db.Projets.AnyAsync(p => p.Id == id && p.Supprime)) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (!e.EnAttente) return ProjetsEndpoints.Conflit("Seul un envoi sans réponse s'annule.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return ProjetsEndpoints.Conflit("Le motif de l'annulation est obligatoire.");
            CircuitBct.Annuler(e, input.Motif.Trim(), user.UserName());
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(new { id = e.Id });
        });
    }

    /// <summary>Annuler un envoi : les fonctions qui annulent un courrier.</summary>
    internal static bool PeutAnnuler(ClaimsPrincipal user) => user.Peut(Droits.CourriersAnnulation);

    /// <summary>
    /// Des plans envoyés sont terminés et l'étape 1 est faite : l'une et l'autre se font ici si leurs conditions sont remplies (plan et modèle déposés,
    /// dessinateur affecté, surface). Renvoie ce qui manque, ou null.
    /// </summary>
    private static async Task<string?> TerminerPlansAsync(ProjetsDbContext db, IFichiersLookup fichiers, Dalle d, string par)
    {
        if (await VersionsEndpoints.ManqueAsync(db, fichiers, d.Id) is { } manque) return manque;
        var v = await db.VersionsPlans.Where(x => x.DalleId == d.Id).OrderByDescending(x => x.Lettre).FirstAsync();
        if (v.Etat != ExecutionDalle.Termine)
        {
            var actives = await db.AffectationsExecution.Where(a => a.DalleId == d.Id && a.Fin == null).OrderBy(a => a.CreatedAt).ToListAsync();
            if (ExecutionDalle.RefusTerminer(v.Etat, true, actives.Count, d.Surface, null) is { } motif) return motif;
            ExecutionEndpoints.Terminer(v, d, actives, par);
        }
        if (d.EtapesFaites == 0)
        {
            db.Etapes.Add(new EtapeDalle { DalleId = d.Id, Numero = 1, FaitPar = par, FaitLe = DateTime.UtcNow });
            d.EtapesFaites = 1;
        }
        d.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Circuit d'une dalle pour l'onglet Exécution : situation, gestes permis et historique complet des envois.</summary>
    internal static object Vue(Projet p, Dalle d, DossierBct dossier, DroitsBct droits, ClaimsPrincipal user, IReadOnlyDictionary<Guid, Dalle> dalles)
    {
        var etat = dossier.Etat(d);
        var attente = dossier.EnAttente(d.Id);
        return new
        {
            code = etat.Code, label = etat.Label,
            peutEnvoyer = !p.Supprime && droits.Envoyer(d.Id), bordereauxPrets = dossier.Prets(d),
            // Envoi en attente, avec les autres dalles du même bordereau auxquelles la même réponse peut s'appliquer.
            attente = attente is null || p.Supprime ? null : new
            {
                envoiId = attente.Id, numero = attente.Numero, envoyeLe = attente.EnvoyeLe, peutRepondre = droits.Repondre(d.Id), peutAnnuler = PeutAnnuler(user),
                autres = dossier.Freres(attente).Where(x => dalles.ContainsKey(x.DalleId) && droits.Repondre(x.DalleId))
                    .Select(x => new { envoiId = x.Id, numero = x.Numero, reference = $"{p.Code}-{dalles[x.DalleId].Suffixe}", emplacement = dalles[x.DalleId].Emplacement }),
            },
            envois = dossier.Envois(d.Id).OrderByDescending(e => e.Numero).Select(e => new
            {
                id = e.Id, numero = e.Numero, version = e.Lettre.ToString(), envoyeLe = e.EnvoyeLe, declarePar = e.DeclarePar, declareLe = e.CreatedAt, repris = e.Repris,
                bordereau = dossier.Bordereau(e.BordereauId) is { } b ? new { id = b.Id, projetId = b.ProjetId, numero = b.Numero, signe = b.Signe } : null,
                reponse = e.Reponse, reponseLe = e.ReponseLe, motif = e.Motif, rapportId = e.RapportId, reponsePar = e.ReponsePar, reponseSaisieLe = e.ReponseSaisieLe,
                annuleLe = e.AnnuleLe, annulePar = e.AnnulePar, annuleMotif = e.AnnuleMotif,
            }),
        };
    }
}
