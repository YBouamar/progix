using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.Modules.Facturation.Pdf;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

public record LigneCourrierInput(Guid? DalleId, string? NumeroPlan, string? Designation, int Nombre);
public record CourrierInput(string Type, DateOnly DateCourrier, string? Lieu, string? Objet, string? Entreprise, bool Modification, List<LigneCourrierInput>? Lignes);

public static class CourriersEndpoints
{
    /// <summary>Bordereaux et attestations : bureau, direction et ingénieurs.</summary>
    public static readonly string[] RolesCourriers = [.. Policies.RolesCommercial, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Attestation de conformité, et avis de conformité des dalles : directeur, chef de projet, responsable administratif.</summary>
    public static readonly string[] RolesAttestation = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif];

    private static readonly string[] RolesDessinateurs = [Roles.DessinateurChef, Roles.Dessinateur];

    /// <summary>Bordereau au bureau de contrôle proposé dans l'écran Courriers : aux seules fonctions qui l'établissent pour toute dalle (décidé le 2026-12-22).</summary>
    private static bool ProposeType(string type, ClaimsPrincipal user) =>
        type == TypesCourrier.Attestation ? user.AUnRole(RolesAttestation) : type != TypesCourrier.BordereauBct || user.AUnRole(Policies.RolesBordereauBct);

    private static IResult Interdit(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").WithTags("Courriers").RequireAuthorization();
        MapBordereauBct(g);

        g.MapGet("/projets/{id:guid}/courriers", async (Guid id, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(RolesCourriers)) return Results.Forbid();
            var p = await projets.ProjetAsync(id, true);
            if (p is null) return Results.NotFound();
            var permises = await circuit.DallesPermisesAsync(user, id);
            var (bct, bet, client, _, _) = await Acteurs(p, projets, partenaires);
            var courriers = await db.Courriers.AsNoTracking().Where(c => c.ProjetId == id).OrderByDescending(c => c.CreatedAt).ToListAsync();
            return Results.Ok(new
            {
                lectureSeule = p.Supprime, peutAnnuler = user.AUnRole(EncaissementsEndpoints.RolesAnnulation),
                peutConformite = user.AUnRole(RolesAttestation),
                preparation = new
                {
                    objet = p.Libelle, entreprise = client, bct, bet, ville = p.Ville,
                    dalles = p.Dalles.Select(d => new { id = d.Id, reference = d.Reference, emplacement = d.Emplacement, surface = d.Surface, realisee = d.EtapesFaites >= 11, conforme = d.Conforme, bordereauBct = permises.Contains(d.Id) }),
                },
                types = TypesCourrier.Labels.Where(t => ProposeType(t.Key, user)).Select(t => new { code = t.Key, label = t.Value }),
                // Un bordereau au bureau de contrôle ne se signe que par qui peut l'établir.
                courriers = courriers.Select(c => Dto(c, ProposeType(c.Type, user))),
            });
        });

        g.MapPost("/projets/{id:guid}/courriers", async (Guid id, CourrierInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(RolesCourriers)) return Results.Forbid();
            var p = await projets.ProjetAsync(id, true);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            return await CreerAsync(p, input, db, projets, partenaires, circuit, user);
        });

        g.MapPost("/courriers/{id:guid}/signer", async (Guid id, SignatureInput input, FacturationDbContext db, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(RolesCourriers)) return Results.Forbid();
            var c = await db.Courriers.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.Type == TypesCourrier.Attestation && !user.AUnRole(RolesAttestation)) return Results.Forbid();
            if (c.Type == TypesCourrier.BordereauBct && await circuit.RefusDroitAsync(user, Dalles(c)) is { } refus) return Interdit(refus);
            return await SignerAsync(c, db, user);
        });

        g.MapPost("/courriers/{id:guid}/annuler", async (Guid id, AnnulationInput input, FacturationDbContext db, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(EncaissementsEndpoints.RolesAnnulation)) return Results.Forbid();
            var c = await db.Courriers.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.Annule) return Conflit("Ce courrier est déjà annulé.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            if (input.Motif.Trim().Length > 500) return Conflit("Le motif ne dépasse pas 500 caractères.");
            // L'envoi d'un bordereau annulé tombe avec lui ; un bordereau qui a reçu une réponse ne s'annule plus.
            if (c.Type == TypesCourrier.BordereauBct && await circuit.AnnulerBordereauAsync(c.Id, input.Motif.Trim(), user.UserName()) is { } refus) return Conflit(refus);
            c.Annule = true; c.MotifAnnulation = input.Motif.Trim(); c.AnnulePar = user.UserName(); c.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(c));
        });

        g.MapGet("/courriers/{id:guid}/pdf", async (Guid id, FacturationDbContext db, IConfiguration config, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(RolesCourriers)) return Results.Forbid();
            var c = await db.Courriers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            return await PdfAsync(c, db, config);
        });
    }

    /// <summary>Crée un courrier : même contrôle et même numérotation, qu'il parte de l'onglet Courriers ou de l'onglet Exécution.</summary>
    private static async Task<IResult> CreerAsync(ProjetResume p, CourrierInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ICircuitBct circuit, ClaimsPrincipal user)
    {
        if (!TypesCourrier.Labels.ContainsKey(input.Type)) return Conflit("Type de courrier inconnu.");
        var (bct, bet, client, bctId, betId) = await Acteurs(p, projets, partenaires);
        var attestation = input.Type == TypesCourrier.Attestation;
        if (attestation && !user.AUnRole(RolesAttestation)) return Results.Forbid();
        var lignes = input.Lignes ?? [];
        if (input.Type == TypesCourrier.BordereauBct)
        {
            // Droit contrôlé dalle par dalle, d'où que vienne la demande ; une dalle validée ou en attente de réponse ne repart pas.
            var dalles = lignes.Select(l => l.DalleId).OfType<Guid>().Distinct().ToList();
            if (lignes.Count > 0 && await circuit.RefusDroitAsync(user, dalles) is { } droit) return Interdit(droit);
            if (await circuit.RefusNouveauAsync(dalles) is { } envoi) return Conflit(envoi);
        }
        if (input.Type != TypesCourrier.BordereauBet && bct is null) return Conflit("Aucun bureau de contrôle n'est rattaché au projet : ajoutez-le dans les partenaires du projet.");
        if (input.Type == TypesCourrier.BordereauBet && bet is null) return Conflit("Aucun bureau d'études n'est rattaché au projet : ajoutez-le dans les partenaires du projet.");
        if (lignes.Count == 0) return Conflit(attestation ? "Sélectionnez au moins une dalle à attester." : "Ajoutez au moins un plan au bordereau.");

        var c = new Courrier
        {
            Entite = p.Entite, Type = input.Type, ProjetId = p.Id, DateCourrier = input.DateCourrier, Lieu = string.IsNullOrWhiteSpace(input.Lieu) ? "Casablanca" : input.Lieu.Trim(),
            Objet = string.IsNullOrWhiteSpace(input.Objet) ? p.Libelle : input.Objet.Trim(), Entreprise = string.IsNullOrWhiteSpace(input.Entreprise) ? client : input.Entreprise.Trim(),
            Bct = bct, Bet = bet, Ville = p.Ville, DestinataireId = input.Type == TypesCourrier.BordereauBct ? bctId : input.Type == TypesCourrier.BordereauBet ? betId : null, Modification = input.Modification && !attestation, EmisPar = user.UserName(),
        };
        foreach (var l in lignes)
        {
            var d = p.Dalles.FirstOrDefault(x => x.Id == l.DalleId);
            if (l.DalleId is not null && d is null) return Conflit("Une dalle sélectionnée n'appartient pas à ce projet.");
            if (attestation)
            {
                if (d is null) return Conflit("Une attestation porte sur des dalles du projet.");
                // L'attestation affirme que pose, mise en tension et injection sont faites.
                if (d.EtapesFaites < 11) return Conflit($"La dalle {NomDalle.Citer(d.Reference, d.Emplacement)} n'est pas encore réalisée : elle ne peut pas être attestée.");
                if (d.Conforme != true) return Conflit($"La dalle {NomDalle.Citer(d.Reference, d.Emplacement)} n'est pas déclarée conforme : seule une dalle conforme figure sur une attestation.");
                c.Lignes.Add(new LigneCourrier { DalleId = d.Id, Reference = d.Reference, Designation = string.IsNullOrWhiteSpace(l.Designation) ? d.Emplacement : l.Designation.Trim(), Surface = d.Surface });
                continue;
            }
            // Le numéro de plan d'une dalle est sa référence : sans saisie, la référence de la dalle est reprise.
            var numeroPlan = string.IsNullOrWhiteSpace(l.NumeroPlan) ? d?.Reference : l.NumeroPlan.Trim();
            if (string.IsNullOrWhiteSpace(numeroPlan)) return Conflit("Le numéro de plan est obligatoire sur chaque ligne.");
            if (l.Nombre <= 0) return Conflit("Le nombre d'exemplaires doit être supérieur à zéro.");
            c.Lignes.Add(new LigneCourrier
            {
                DalleId = d?.Id, Reference = d?.Reference, NumeroPlan = numeroPlan, Nombre = l.Nombre, Surface = d?.Surface,
                Designation = string.IsNullOrWhiteSpace(l.Designation) ? d?.Emplacement ?? "" : l.Designation.Trim(),
            });
        }
        c.Numero = await NumerotationCourriers.SuivantAsync(db, c);
        db.Courriers.Add(c);
        await db.SaveChangesAsync();
        return Results.Ok(Dto(c));
    }

    private static async Task<IResult> SignerAsync(Courrier c, FacturationDbContext db, ClaimsPrincipal user)
    {
        if (c.Annule) return Conflit("Ce courrier est annulé.");
        if (c.Jeton is not null) return Conflit("Ce courrier est déjà signé.");
        c.SignePar = user.UserName(); c.SigneLe = DateTime.UtcNow; c.Jeton = PdfEndpoints.NouveauJeton();
        await db.SaveChangesAsync();
        return Results.Ok(Dto(c));
    }

    private static async Task<IResult> PdfAsync(Courrier c, FacturationDbContext db, IConfiguration config)
    {
        if (c.Jeton is null) return Conflit("Ce document n'est pas encore signé : signez-le avant de l'imprimer ou de l'envoyer.");
        var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == c.Entite);
        if (e is null) return Conflit("L'entité émettrice n'est pas paramétrée.");
        return Results.File(CourrierPdf.Generer(c, e, PdfEndpoints.Lien(config, c.Jeton)), "application/pdf", $"{(c.Type == TypesCourrier.BordereauBet ? "bordereau-depot-" : c.Type == TypesCourrier.BordereauBct ? "bordereau-envoi-" : "")}{c.Numero.Replace('/', '-')}.pdf");
    }

    /// <summary>
    /// Bordereau d'envoi des plans au bureau de contrôle, depuis l'onglet Exécution (décidé le 2026-12-22) : établi et signé par le dessinateur affecté à chaque dalle,
    /// le dessinateur en chef, le chef de projet, le responsable administratif et le directeur (voir ICircuitBct). Il garde sa place parmi les courriers du projet. Hors du module « Courriers » des habilitations : le droit se contrôle ici.
    /// </summary>
    private static void MapBordereauBct(RouteGroupBuilder g)
    {
        g.MapGet("/projets/{id:guid}/bordereau-bct", async (Guid id, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ICircuitBct circuit, IHabilitations habilitations, ClaimsPrincipal user) =>
        {
            if (!await LitBordereauBctAsync(habilitations, user)) return Results.Forbid();
            var p = await projets.ProjetAsync(id, true);
            if (p is null) return Results.NotFound();
            var permises = p.Supprime ? new HashSet<Guid>() : await circuit.DallesPermisesAsync(user, id);
            var (bct, bet, client, _, _) = await Acteurs(p, projets, partenaires);
            var courriers = await db.Courriers.AsNoTracking().Where(c => c.ProjetId == id && c.Type == TypesCourrier.BordereauBct).OrderByDescending(c => c.CreatedAt).ToListAsync();
            var vues = new List<object>();
            foreach (var c in courriers)
                vues.Add(new { courrier = Dto(c), dalles = Dalles(c), peutSigner = !p.Supprime && !c.Annule && await circuit.RefusDroitAsync(user, Dalles(c)) is null });
            return Results.Ok(new
            {
                preparation = new
                {
                    objet = p.Libelle, entreprise = client, bct, bet, ville = p.Ville,
                    dalles = p.Dalles.Select(d => new { id = d.Id, reference = d.Reference, emplacement = d.Emplacement, surface = d.Surface, realisee = d.EtapesFaites >= 11, conforme = d.Conforme, bordereauBct = permises.Contains(d.Id) }),
                },
                bordereaux = vues,
            });
        });

        g.MapPost("/projets/{id:guid}/bordereau-bct", async (Guid id, CourrierInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            // Sans aucune ligne, la personne doit au moins pouvoir établir un bordereau quelque part dans le projet.
            if ((input.Lignes ?? []).Count == 0 && await circuit.RefusDroitAsync(user, []) is { } droit && (await circuit.DallesPermisesAsync(user, id)).Count == 0) return Interdit(droit);
            var p = await projets.ProjetAsync(id, true);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return Conflit("Un projet supprimé est en lecture seule.");
            // Le type envoyé ne compte pas : cette route n'établit que le bordereau au bureau de contrôle.
            return await CreerAsync(p, input with { Type = TypesCourrier.BordereauBct }, db, projets, partenaires, circuit, user);
        });

        g.MapPost("/projets/{id:guid}/bordereau-bct/{cid:guid}/signer", async (Guid id, Guid cid, FacturationDbContext db, ICircuitBct circuit, ClaimsPrincipal user) =>
        {
            var c = await db.Courriers.FirstOrDefaultAsync(x => x.Id == cid && x.ProjetId == id && x.Type == TypesCourrier.BordereauBct);
            if (c is null) return Results.NotFound();
            return await circuit.RefusDroitAsync(user, Dalles(c)) is { } refus ? Interdit(refus) : await SignerAsync(c, db, user);
        });

        g.MapGet("/projets/{id:guid}/bordereau-bct/{cid:guid}/pdf", async (Guid id, Guid cid, FacturationDbContext db, IHabilitations habilitations, IConfiguration config, ClaimsPrincipal user) =>
        {
            if (!await LitBordereauBctAsync(habilitations, user)) return Results.Forbid();
            var c = await db.Courriers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid && x.ProjetId == id && x.Type == TypesCourrier.BordereauBct);
            return c is null ? Results.NotFound() : await PdfAsync(c, db, config);
        });
    }

    /// <summary>Lecture des bordereaux au bureau de contrôle : qui lit les courriers du projet, et les dessinateurs, affectés ou non.</summary>
    private static async Task<bool> LitBordereauBctAsync(IHabilitations habilitations, ClaimsPrincipal user) =>
        await habilitations.NiveauAsync(user, Habilitations.Courriers) >= Habilitations.Lecture
        || (user.AUnRole(RolesDessinateurs) && await habilitations.NiveauAsync(user, Habilitations.Execution) >= Habilitations.Lecture);

    private static List<Guid> Dalles(Courrier c) => c.Lignes.Select(l => l.DalleId).OfType<Guid>().Distinct().ToList();

    private static async Task<(string? Bct, string? Bet, string? Client, Guid? BctId, Guid? BetId)> Acteurs(ProjetResume p, IProjetsLookup projets, IPartenairesLookup partenaires)
    {
        var intervenants = await projets.IntervenantsAsync(p.Id);
        var noms = await partenaires.NomsAsync(intervenants.Select(i => i.PartenaireId).Append(p.ClientId));
        (string?, Guid?) Qui(string role)
        {
            var i = intervenants.FirstOrDefault(x => x.Role == role && !string.IsNullOrWhiteSpace(noms.GetValueOrDefault(x.PartenaireId)));
            return i is null ? (null, null) : (noms[i.PartenaireId], i.PartenaireId);
        }
        var (bct, bctId) = Qui("bct"); var (bet, betId) = Qui("bet");
        return (bct, bet, noms.GetValueOrDefault(p.ClientId), bctId, betId);
    }

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    private static object Dto(Courrier c, bool peutSigner = true) => new
    {
        peutSigner,
        id = c.Id, numero = c.Numero, ancienNumero = c.AncienNumero, type = c.Type, typeLabel = TypesCourrier.Labels.GetValueOrDefault(c.Type, c.Type), dateCourrier = c.DateCourrier,
        objet = c.Objet, modification = c.Modification, nbLignes = c.Lignes.Count, emisPar = c.EmisPar, signePar = c.SignePar, signeLe = c.SigneLe,
        annule = c.Annule, motifAnnulation = c.MotifAnnulation, annulePar = c.AnnulePar,
    };
}
