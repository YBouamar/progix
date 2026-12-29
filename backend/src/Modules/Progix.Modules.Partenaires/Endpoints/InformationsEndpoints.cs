using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Endpoints;

public record LienInput(string? Repere, Guid? PartenaireId);
public record DecisionInput(bool Accepter);

/// <summary>
/// Côté PROGIX du lien de saisie (décidé le 2026-12-23) : création et annulation des liens, suivi, réceptions à traiter, fiches à vérifier et avis
/// de la cloche. Droits : ceux de la modification d'un client, en lecture comme en écriture.
/// </summary>
public static class InformationsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/partenaires/informations").WithTags("Informations client").RequireAuthorization(Policies.Commercial)
            .AddEndpointFilter(async (contexte, suite) =>
            {
                var niveau = await NiveauAsync(contexte.HttpContext);
                return niveau >= Habilitations.Ecriture ? await suite(contexte)
                    : Results.Json(new { message = Habilitations.Refus(Habilitations.Clients, niveau) }, statusCode: StatusCodes.Status403Forbidden);
            });

        g.MapGet("/liens", async (PartenairesDbContext db, Guid? partenaireId) =>
        {
            var maintenant = DateTime.UtcNow;
            var demandes = await db.DemandesInformations.AsNoTracking().Where(d => partenaireId == null || d.PartenaireId == partenaireId)
                .OrderByDescending(d => d.CreatedAt).Take(200).ToListAsync();
            var ids = demandes.Select(d => d.Id).ToList();
            var receptions = (await db.ReceptionsInformations.AsNoTracking().Where(r => ids.Contains(r.DemandeId)).ToListAsync()).ToDictionary(r => r.DemandeId);
            var fiches = await FichesAsync(db, demandes.Where(d => d.PartenaireId != null).Select(d => d.PartenaireId!.Value).Concat(receptions.Values.SelectMany(r => r.Fiches.Select(f => f.PartenaireId))));
            return Results.Ok(demandes.Select(d =>
            {
                var r = receptions.GetValueOrDefault(d.Id);
                return new
                {
                    d.Id, d.Repere, d.PartenaireId, partenaire = d.PartenaireId is { } p ? fiches.GetValueOrDefault(p)?.NomAffiche : null, etat = d.EtatAu(maintenant),
                    d.CreePar, creeLe = d.CreatedAt, d.ExpireLe, d.RempliLe, d.AnnuleLe, d.AnnulePar,
                    reception = r is null ? null : new
                    {
                        r.Id, r.Etat, propositions = r.Propositions.Count(x => x.Etat == Proposition.EnAttente),
                        aVerifier = r.Fiches.Count(f => fiches.GetValueOrDefault(f.PartenaireId) is { AVerifier: true, Supprime: false }),
                    },
                };
            }));
        });

        // Le lien complet n'est donné qu'ici, une seule fois : seule l'empreinte du jeton est enregistrée.
        g.MapPost("/liens", async (LienInput input, PartenairesDbContext db, ServiceInformations service, ClaimsPrincipal user, IConfiguration config, HttpContext http, ILoggerFactory journaux) =>
        {
            var repere = SaisiePublique.Net(input.Repere);
            if (repere is null && input.PartenaireId is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["repere"] = ["Donnez un repère à cette demande."] });
            if (repere?.Length > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["repere"] = ["200 caractères au plus."] });
            var maintenant = DateTime.UtcNow;
            await using var tx = await db.Database.BeginTransactionAsync();
            if (input.PartenaireId is { } id)
            {
                // Le verrou sur la fiche évite deux liens ouverts en même temps pour elle.
                if (await service.VerrouillerFicheAsync(id) is not { } fiche) return Results.NotFound();
                if (fiche.Supprime) return PartenairesEndpoints.FicheSupprimee();
                if (fiche.Archive) return Conflit("Cette fiche est archivée : restaurez-la avant de demander ses informations.");
                await db.DemandesInformations.Where(d => d.PartenaireId == id && d.Etat == EtatsLien.EnAttente && d.ExpireLe > maintenant)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.Etat, EtatsLien.Annule).SetProperty(d => d.AnnuleLe, maintenant).SetProperty(d => d.AnnulePar, user.UserName()));
            }
            var jeton = DemandeInformations.NouveauJeton();
            var demande = new DemandeInformations
            {
                Empreinte = DemandeInformations.EmpreinteDe(jeton), Repere = repere, PartenaireId = input.PartenaireId, CreatedAt = maintenant,
                ExpireLe = maintenant.AddDays(DemandeInformations.JoursDeValidite), CreeParId = user.UserId(), CreePar = user.UserName(),
            };
            db.DemandesInformations.Add(demande);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            Journal(journaux).LogInformation("Informations client : lien {Lien} créé par {Utilisateur}", demande.Id, demande.CreeParId);
            http.Response.Headers.CacheControl = "no-store";
            // Le jeton est dans le fragment : le navigateur ne l'envoie à aucun serveur.
            return Results.Ok(new { demande.Id, demande.ExpireLe, lien = $"{(config["App:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}/informations#{jeton}" });
        });

        g.MapPost("/liens/{id:guid}/annuler", async (Guid id, PartenairesDbContext db, ClaimsPrincipal user, ILoggerFactory journaux) =>
        {
            var maintenant = DateTime.UtcNow;
            var par = user.UserName();
            var n = await db.DemandesInformations.Where(d => d.Id == id && d.Etat == EtatsLien.EnAttente && d.ExpireLe > maintenant)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Etat, EtatsLien.Annule).SetProperty(d => d.AnnuleLe, maintenant).SetProperty(d => d.AnnulePar, par));
            if (n == 0) return await db.DemandesInformations.AnyAsync(d => d.Id == id) ? Conflit("Ce lien n'est plus en attente : il a déjà servi, expiré ou été annulé.") : Results.NotFound();
            Journal(journaux).LogInformation("Informations client : lien {Lien} annulé par {Utilisateur}", id, user.UserId());
            return Results.NoContent();
        });

        g.MapGet("/receptions/{id:guid}", async (Guid id, PartenairesDbContext db, ServiceInformations service) => await VueAsync(db, service, id));

        // Propositions en attente d'une fiche, montrées dans la fiche elle-même.
        g.MapGet("/fiches/{id:guid}/propositions", async (Guid id, PartenairesDbContext db) =>
        {
            if (await db.Partenaires.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) is not { } fiche) return Results.NotFound();
            var receptions = await db.ReceptionsInformations.AsNoTracking().Where(r => r.Etat == EtatsReception.Propositions).OrderBy(r => r.CreatedAt).ToListAsync();
            return Results.Ok(receptions.SelectMany(r => r.Propositions.Where(p => p.PartenaireId == id && p.Etat == Proposition.EnAttente)
                .Select(p => new { receptionId = r.Id, recueLe = r.CreatedAt, p.Id, p.Champ, p.Valeur, actuelle = ServiceInformations.Actuelle(fiche, p.Champ) })));
        });

        g.MapPost("/receptions/{id:guid}/propositions/{proposition:guid}", async (Guid id, Guid proposition, DecisionInput input, PartenairesDbContext db, ServiceInformations service, ClaimsPrincipal user) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            if (await service.VerrouillerReceptionAsync(id) is not { } r) return Results.NotFound();
            var i = r.Propositions.FindIndex(p => p.Id == proposition);
            if (i < 0) return Results.NotFound();
            if (r.Propositions[i].Etat != Proposition.EnAttente) return Conflit("Cette proposition a déjà été traitée.");
            if (input.Accepter && await service.EcrireAsync(r, r.Propositions[i]) is { } refus) return Conflit(refus);
            r.Propositions = [.. r.Propositions.Select((p, j) => j != i ? p : p with { Etat = input.Accepter ? Proposition.Acceptee : Proposition.Refusee, Par = user.UserName(), Le = DateTime.UtcNow })];
            ServiceInformations.Solder(r, user.UserName());
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (PartenairesEndpoints.IdentifiantPris(e)) { return Conflit("Cet identifiant vient d'être pris par une autre fiche."); }
            await tx.CommitAsync();
            return await VueAsync(db, service, id);
        });

        // Doublon : la personne rattache les informations à la fiche qui porte déjà l'identifiant (mêmes règles qu'une fiche existante), ou les écarte.
        g.MapPost("/receptions/{id:guid}/rattacher", async (Guid id, PartenairesDbContext db, ServiceInformations service, ClaimsPrincipal user) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            if (await service.VerrouillerReceptionAsync(id) is not { } r) return Results.NotFound();
            if (r.Etat != EtatsReception.Doublon || r.Contenu is not { } infos) return Conflit("Cette réception a déjà été traitée.");
            var visee = await db.DemandesInformations.Where(d => d.Id == r.DemandeId).Select(d => d.PartenaireId).FirstAsync();
            // Fiche qui porte l'identifiant aujourd'hui ; s'il s'est libéré, la réception suit son cours normal.
            var porteur = await service.PorteurAsync(infos, visee);
            if (porteur?.Supprime == true) return Conflit($"{porteur.NomAffiche} est une fiche supprimée : restaurez-la avant de lui rattacher ces informations.");
            var cible = porteur?.Id ?? visee;
            await service.AppliquerAsync(r, infos, cible, user.UserName());
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (PartenairesEndpoints.IdentifiantPris(e)) { return Conflit("Cet identifiant vient d'être pris par une autre fiche : recommencez."); }
            await tx.CommitAsync();
            return await VueAsync(db, service, id);
        });

        g.MapPost("/receptions/{id:guid}/ecarter", async (Guid id, PartenairesDbContext db, ServiceInformations service, ClaimsPrincipal user) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            if (await service.VerrouillerReceptionAsync(id) is not { } r) return Results.NotFound();
            if (r.Etat != EtatsReception.Doublon) return Conflit("Cette réception a déjà été traitée.");
            r.Etat = EtatsReception.Ecartee;
            r.TraiteeLe = DateTime.UtcNow;
            r.TraiteePar = user.UserName();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return await VueAsync(db, service, id);
        });

        app.MapPost("/api/partenaires/{id:guid}/verifier", async (Guid id, PartenairesDbContext db, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            var par = user.UserName();
            var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return PartenairesEndpoints.FicheSupprimee();
            if (!p.AVerifier) return Conflit("Cette fiche n'est pas à vérifier.");
            (p.AVerifier, p.VerifieLe, p.VerifiePar) = (false, maintenant, par);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithTags("Clients et partenaires").RequireAuthorization(Policies.Commercial);

        // Avis de la cloche, au format des autres sources : tant qu'il reste quelque chose à faire, pour la personne qui a créé le lien, le chef de projet et le directeur.
        app.MapGet("/api/notifications/informations", async (PartenairesDbContext db, ClaimsPrincipal user, HttpContext http) =>
        {
            var maintenant = DateTime.UtcNow;
            if (await NiveauAsync(http) < Habilitations.Ecriture) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var moi = user.UserId();
            var dirige = user.AUnRole(Policies.RolesDirection);
            var recues = await db.ReceptionsInformations.AsNoTracking()
                .Join(db.DemandesInformations.AsNoTracking().Where(d => dirige || d.CreeParId == moi), r => r.DemandeId, d => d.Id, (r, d) => new { R = r, D = d })
                .OrderByDescending(x => x.R.CreatedAt).Take(200).ToListAsync();
            var fiches = await FichesAsync(db, recues.SelectMany(x => x.R.Fiches.Select(f => f.PartenaireId)).Concat(recues.Where(x => x.D.PartenaireId != null).Select(x => x.D.PartenaireId!.Value)));
            var items = new List<object>();
            foreach (var x in recues)
            {
                var propositions = x.R.Propositions.Count(p => p.Etat == Proposition.EnAttente && fiches.GetValueOrDefault(p.PartenaireId)?.Supprime != true);
                var aVerifier = x.R.Fiches.Count(f => fiches.GetValueOrDefault(f.PartenaireId) is { AVerifier: true, Supprime: false });
                var reste = new List<string>();
                if (x.R.Etat == EtatsReception.Doublon) reste.Add("doublon à traiter");
                if (propositions > 0) reste.Add(propositions == 1 ? "1 proposition à examiner" : $"{propositions} propositions à examiner");
                if (aVerifier > 0) reste.Add(aVerifier == 1 ? "1 fiche à vérifier" : $"{aVerifier} fiches à vérifier");
                if (reste.Count == 0) continue;
                var nom = x.D.PartenaireId is { } id ? fiches.GetValueOrDefault(id)?.NomAffiche : null;
                items.Add(new
                {
                    id = $"{x.R.Id:N}-informations", genre = "informations", le = x.R.CreatedAt, titre = $"Informations reçues · {x.D.Repere ?? nom}",
                    texte = $"Le client a rempli son lien : {string.Join(", ", reste)}", par = (string?)null, niveau = (string?)null, lien = $"/clients?reception={x.R.Id}",
                });
            }
            return Results.Ok(new { maintenant, items = items.Take(50) });
        }).WithTags("Tableau de bord").RequireAuthorization();
    }

    private static IResult Conflit(string message) => Results.Conflict(new { message });
    private static ILogger Journal(ILoggerFactory journaux) => journaux.CreateLogger(typeof(ServiceInformations).FullName!);
    private static Task<int> NiveauAsync(HttpContext http) =>
        ((IHabilitations)http.RequestServices.GetService(typeof(IHabilitations))!).NiveauAsync(http.User, Habilitations.Clients, http.RequestAborted);

    private static async Task<Dictionary<Guid, Partenaire>> FichesAsync(PartenairesDbContext db, IEnumerable<Guid> ids)
    {
        var liste = ids.Distinct().ToList();
        return await db.Partenaires.AsNoTracking().Where(p => liste.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
    }

    private static async Task<IResult> VueAsync(PartenairesDbContext db, ServiceInformations service, Guid id)
    {
        if (await db.ReceptionsInformations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id) is not { } r) return Results.NotFound();
        var d = await db.DemandesInformations.AsNoTracking().FirstAsync(x => x.Id == r.DemandeId);
        var fiches = await FichesAsync(db, r.Fiches.Select(f => f.PartenaireId).Concat(r.Propositions.Select(p => p.PartenaireId)).Concat(d.PartenaireId is { } v ? [v] : []));
        var porteur = r is { Etat: EtatsReception.Doublon, Contenu: { } infos } ? await service.PorteurAsync(infos, d.PartenaireId) : null;
        return Results.Ok(new
        {
            r.Id, r.Etat, recueLe = r.CreatedAt, r.TraiteeLe, r.TraiteePar, r.Contenu, d.Repere, partenaire = d.PartenaireId is { } p ? fiches.GetValueOrDefault(p)?.NomAffiche : null,
            doublon = porteur is null ? null : new { porteur.Id, nom = PartenairesEndpoints.Citer(porteur) },
            fiches = r.Fiches.Where(f => fiches.ContainsKey(f.PartenaireId)).Select(f => fiches[f.PartenaireId] is var x
                ? new { id = x.Id, nom = x.NomAffiche, typeLabel = TypesPartenaire.Labels.GetValueOrDefault(x.Type, x.Type), f.Action, x.AVerifier } : null),
            propositions = r.Propositions.Where(p => fiches.ContainsKey(p.PartenaireId)).Select(p => new
            {
                p.Id, p.PartenaireId, fiche = fiches[p.PartenaireId].NomAffiche, p.Champ, p.Valeur, actuelle = ServiceInformations.Actuelle(fiches[p.PartenaireId], p.Champ), p.Etat, p.Par, p.Le,
            }),
        });
    }
}
