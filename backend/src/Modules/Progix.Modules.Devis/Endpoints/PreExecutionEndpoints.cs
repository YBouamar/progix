using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

public record PreExecutionInput(List<LigneInput>? Lignes);

/// <param name="Dalles">Dalles dont les exports viennent d'être déposés ; absentes : toutes celles qui ont des exports. Les autres lignes gardent leur saisie.</param>
public record RepriseAdaptInput(List<Guid>? Dalles);

/// <summary>
/// Pré-exécution d'un projet : chiffrage refait sur les plans d'étude après la validation du devis, comparé au devis validé.
/// Sans impression, remise, modalités ni suivi d'envoi. Les fichiers d'étude joints servent ensuite aux dessinateurs.
/// Points d'accès sous /api/devis : lus par les rôles qui voient les devis, soumis au module « Devis » des habilitations.
/// </summary>
public static class PreExecutionEndpoints
{
    /// <summary>Saisie de la pré-exécution : les rôles qui modifient les devis (pas l'administrateur, en consultation).</summary>
    internal static bool PeutModifier(ClaimsPrincipal user) => user.AUnRole(Policies.RolesDevis) && DevisEtatsEndpoints.PeutEcrire(user);

    /// <summary>Validation et réouverture : les mêmes rôles (décidé le 2026-12-11, « validation par ceux qui modifient les devis »).</summary>
    internal static bool PeutValider(ClaimsPrincipal user) => PeutModifier(user);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/devis/projet/{projetId:guid}/pre-execution").WithTags("Pré-exécution").RequireAuthorization(Policies.Devis);

        g.MapGet("/", async (Guid projetId, DevisDbContext db, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var projet = await projets.ProjetAsync(projetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            var p = await db.PreExecutions.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.ProjetId == projetId);
            if (p is null)
            {
                var devis = await ControleEcarts.DevisValideAsync(db, projetId);
                return Results.Ok(new
                {
                    existe = false, peutDemarrer = PeutModifier(user) && devis is not null && !projet.Supprime,
                    devis = devis is null ? null : new { id = devis.Id, numero = devis.Numero, version = devis.Version, totalHT = devis.TotalHT },
                });
            }
            // En cours : la grille suit les dalles actuelles du projet (ajouts, retraits, surfaces).
            if (p.Etat == EtatsPreExecution.EnCours) { PreExecutions.Synchroniser(p, projet.Dalles); PreExecutions.Recalculer(p); }
            return Results.Ok(await Detail(p, db, user, projet.Supprime, projet.Dalles));
        });

        g.MapPost("/", async (Guid projetId, DevisDbContext db, IProjetsLookup projets, IControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            if (!PeutModifier(user)) return Results.Forbid();
            var projet = await projets.ProjetAsync(projetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return DevisEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (await db.PreExecutions.AnyAsync(x => x.ProjetId == projetId)) return DevisEndpoints.Conflit("La pré-exécution de ce projet est déjà commencée.");
            var devis = await ControleEcarts.DevisValideAsync(db, projetId);
            if (devis is null) return DevisEndpoints.Conflit("La pré-exécution commence après la validation d'un devis par le client.");
            var p = PreExecutions.Initialiser(devis, projetId, projet.Dalles, user.UserName());
            db.PreExecutions.Add(p);
            await db.SaveChangesAsync();
            await ecarts.SynchroniserAsync(projetId);
            return Results.Ok(await Detail(p, db, user, false, projet.Dalles));
        });

        g.MapPut("/", async (Guid projetId, PreExecutionInput input, DevisDbContext db, IProjetsLookup projets, IControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            if (!PeutModifier(user)) return Results.Forbid();
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat != EtatsPreExecution.EnCours) return DevisEndpoints.Conflit("Pré-exécution validée : rouvrez-la pour la modifier.");

            var dejaSaisis = p.Lignes.SelectMany(l => l.Systemes.Select(s => s.Torons)).ToHashSet();
            if (SaisiePoutres.Refus(input.Lignes ?? [], SaisiePoutres.Torons(p.Lignes.Select(l => l.Poutres))) is { } refusPoutres)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["lignes"] = [refusPoutres] });
            foreach (var l in input.Lignes ?? [])
            {
                if (l.RatioActif < 0 || l.RatioPassif < 0 || l.Surface < 0 || (l.Systemes ?? []).Any(s => s.Torons is < 1 or > 99 || s.Ancrages < 0 || s.Gaine < 0))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["lignes"] = ["Les surfaces, ratios, ancrages et gaines ne peuvent pas être négatifs."] });
                if (l.Surface > 1_000_000)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["lignes"] = ["Une surface ne dépasse pas 1 000 000 m²."] });
                if ((l.Systemes ?? []).FirstOrDefault(s => (s.Ancrages > 0 || s.Gaine > 0) && !SystemesAncrage.Existe(s.Torons) && !dejaSaisis.Contains(s.Torons)) is { } inconnu)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["lignes"] = [$"Type d'ancrage S{inconnu.Torons} inconnu : les types existants sont {SystemesAncrage.Liste}."] });
            }
            PreExecutions.Synchroniser(p, projet!.Dalles);
            foreach (var li in input.Lignes ?? [])
            {
                // Chaque ligne envoyée porte l'identifiant de sa dalle.
                if (p.Lignes.FirstOrDefault(x => x.DalleId == li.Id) is not { } l) continue;
                if (p.ParPoutres)
                {
                    if (li.Poutres is not null) l.Poutres = SaisiePoutres.Lire(li.Poutres);
                    continue;
                }
                // Surface envoyée : celle des nouveaux plans ; égale à celle de la dalle (ou 0), la ligne suit la dalle.
                PreExecutions.SaisirSurface(l, li.Surface, projet.Dalles.First(d => d.Id == l.DalleId).Surface);
                l.RatioActif = li.RatioActif;
                l.RatioPassif = li.RatioPassif;
                l.Systemes = (li.Systemes ?? []).Where(s => s.Ancrages > 0 || s.Gaine > 0).GroupBy(s => s.Torons).Select(x => x.First())
                    .OrderBy(s => s.Torons).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();
            }
            PreExecutions.Recalculer(p);
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await ecarts.SynchroniserAsync(projetId);
            return Results.Ok(await Detail(p, db, user, false, projet.Dalles));
        });

        // Reprise des exports ADAPT de la pré-exécution (PTTotal, RebarTotal), déposés à part de ceux du devis.
        // Les ancrages lus suivent la case « Doubler les ancrages » de chaque dalle (appliquée par IProjetsLookup).
        g.MapPost("/adapt", async (Guid projetId, RepriseAdaptInput? input, DevisDbContext db, IProjetsLookup projets, IControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            if (!PeutModifier(user)) return Results.Forbid();
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat != EtatsPreExecution.EnCours) return DevisEndpoints.Conflit("Pré-exécution validée : rouvrez-la pour la modifier.");
            if (p.ParPoutres) return DevisEndpoints.Conflit("Projet Poutre : chaque poutre reçoit son propre fichier PTTotal.");
            PreExecutions.Synchroniser(p, projet!.Dalles);
            var visees = input?.Dalles is { Count: > 0 } choisies ? choisies.ToHashSet() : null;
            var reprises = 0;
            foreach (var l in p.Lignes.Where(l => visees is null || visees.Contains(l.DalleId)))
                if (projet.Dalles.FirstOrDefault(d => d.Id == l.DalleId) is { } dalle && PreExecutions.ReprendreAdapt(l, dalle.AdaptPreExecution, dalle.Surface)) reprises++;
            if (reprises == 0) return DevisEndpoints.Conflit("Aucune dalle n'a de fichiers ADAPT de pré-exécution : déposez d'abord les fichiers PTTotal et RebarTotal.");
            PreExecutions.Recalculer(p);
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await ecarts.SynchroniserAsync(projetId);
            return Results.Ok(await Detail(p, db, user, false, projet.Dalles));
        });

        // Nouveau PTTotal d'une poutre : lu et gardé avec les fichiers d'étude de la pré-exécution.
        g.MapPost("/pttotal", async (Guid projetId, IFormFile fichier, DevisDbContext db, IProjetsLookup projets, ILecturePoutre lecture, IFichiersContenu depot, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!PeutModifier(user)) return Results.Forbid();
            var (p, _, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat != EtatsPreExecution.EnCours) return DevisEndpoints.Conflit("Pré-exécution validée : rouvrez-la pour la modifier.");
            return await SaisiePoutres.LirePttotalAsync(fichier, FichiersPreExecution.Code, projetId, lecture, depot, user, ct);
        }).DisableAntiforgery();

        // Validation : la pré-exécution est figée, ses fichiers d'étude aussi. Elle se rouvre au besoin.
        g.MapPost("/valider", async (Guid projetId, DevisDbContext db, IProjetsLookup projets, IControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            if (!PeutValider(user)) return Results.Forbid();
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat == EtatsPreExecution.Validee) return DevisEndpoints.Conflit("Cette pré-exécution est déjà validée.");
            PreExecutions.Synchroniser(p, projet!.Dalles);
            PreExecutions.Recalculer(p);
            if (p.ParPoutres && SaisiePoutres.RefusComplet(p.Lignes.OrderBy(l => l.Ordre).Select(l => (l.Reference, l.Emplacement, (IReadOnlyList<PoutreLigne>)l.Poutres))) is { } incomplet)
                return DevisEndpoints.Conflit(incomplet);
            if (!p.ParPoutres && p.Lignes.Any(l => l.RatioActif <= 0)) return DevisEndpoints.Conflit("Chaque dalle doit avoir un ratio actif avant la validation.");
            p.Etat = EtatsPreExecution.Validee; p.ValideeLe = DateTime.UtcNow; p.ValideePar = user.UserName(); p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await ecarts.SynchroniserAsync(projetId);
            return Results.Ok(await Detail(p, db, user, false, projet.Dalles));
        });

        g.MapPost("/rouvrir", async (Guid projetId, DevisDbContext db, IProjetsLookup projets, IControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            if (!PeutValider(user)) return Results.Forbid();
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat != EtatsPreExecution.Validee) return DevisEndpoints.Conflit("Cette pré-exécution est déjà en cours.");
            p.Etat = EtatsPreExecution.EnCours; p.ValideeLe = null; p.ValideePar = null; p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await ecarts.SynchroniserAsync(projetId);
            return Results.Ok(await Detail(p, db, user, false, projet!.Dalles));
        });

        // Trame Excel et import : les mêmes que pour un devis, avec le forfait du devis validé.
        g.MapGet("/import/modele", async (Guid projetId, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires) =>
        {
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            PreExecutions.Synchroniser(p!, projet!.Dalles);
            if (p!.ParPoutres)
                return DevisImportEndpoints.Classeur(TramePoutres.Trame(DallesPoutres(p), p.CoefficientPoutre), $"trame-poutres-pre-execution-{projet.Code}.xlsx");
            var client = (await partenaires.FichesAsync([projet.ClientId])).GetValueOrDefault(projet.ClientId);
            var grille = (await db.ParametresAsync()).Forfaits.OrderBy(t => t.APartirDe).ToList();
            var contenu = DevisImportEndpoints.TrameCalcul(CommeDevis(p!), projet, client?.Nom, grille, p!.Forfait);
            return DevisImportEndpoints.Classeur(contenu, $"trame-pre-execution-{projet.Code}.xlsx");
        }).RequireAuthorization(pol => pol.RequireAssertion(c => PeutModifier(c.User)));

        g.MapPost("/import", async (Guid projetId, IFormFile fichier, DevisDbContext db, IProjetsLookup projets) =>
        {
            var (p, projet, refus) = await ChargerAsync(projetId, db, projets);
            if (refus is not null) return refus;
            if (p!.Etat != EtatsPreExecution.EnCours) return DevisEndpoints.Conflit("Pré-exécution validée : rouvrez-la pour importer.");
            PreExecutions.Synchroniser(p, projet!.Dalles);
            if (p.ParPoutres) return TramePoutres.Analyser(fichier, DallesPoutres(p), p.CoefficientPoutre);
            return DevisImportEndpoints.Analyser(fichier, CommeDevis(p).Lignes, avecRemise: false);
        }).DisableAntiforgery().RequireAuthorization(pol => pol.RequireAssertion(c => PeutModifier(c.User)));
    }

    private static async Task<(PreExecution? P, ProjetResume? Projet, IResult? Refus)> ChargerAsync(Guid projetId, DevisDbContext db, IProjetsLookup projets)
    {
        var projet = await projets.ProjetAsync(projetId, avecDalles: true);
        if (projet is null) return (null, null, Results.NotFound());
        if (projet.Supprime) return (null, projet, DevisEndpoints.Conflit("Un projet supprimé est en lecture seule."));
        var p = await db.PreExecutions.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.ProjetId == projetId);
        return p is null ? (null, projet, DevisEndpoints.Conflit("La pré-exécution de ce projet n'est pas commencée.")) : (p, projet, null);
    }

    /// <summary>La dalle sert d'identifiant à l'écran, comme dans <see cref="CommeDevis"/>.</summary>
    private static List<DallePoutres> DallesPoutres(PreExecution p) =>
        p.Lignes.OrderBy(l => l.Ordre).Select(l => new DallePoutres(l.DalleId, l.Reference, l.Emplacement, l.Poutres)).ToList();

    /// <summary>Lignes de la pré-exécution sous la forme d'un devis, pour réutiliser la trame et la lecture Excel du devis.</summary>
    private static DevisEntete CommeDevis(PreExecution p) => new()
    {
        Numero = p.DevisNumero, Version = p.DevisVersion, Forfait = p.Forfait,
        Lignes = p.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneDevis
        {
            // La dalle sert d'identifiant de ligne à l'écran : une dalle ajoutée n'a pas encore de ligne enregistrée.
            Id = l.DalleId, DalleId = l.DalleId, Ordre = l.Ordre, Reference = l.Reference, Emplacement = l.Emplacement, Surface = l.Surface,
            RatioActif = l.RatioActif, RatioPassif = l.RatioPassif, Systemes = l.Systemes,
        }).ToList(),
    };

    private static async Task<object> Detail(PreExecution p, DevisDbContext db, ClaimsPrincipal user, bool supprime, IReadOnlyList<DalleResume> dalles)
    {
        var devis = await db.Devis.AsNoTracking().Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == p.DevisId);
        var lignesDevis = devis?.Lignes ?? [];
        var ecarts = PreExecutions.Ecarts(p, lignesDevis).ToDictionary(e => e.DalleId);
        var totalDevis = devis?.TotalHT ?? 0;
        return new
        {
            existe = true, id = p.Id, etat = p.Etat, forfait = p.Forfait, surfaceTotale = p.SurfaceTotale, totalHT = p.TotalHT,
            // Écart = devis moins pré-exécution : positif quand le devis dépasse la pré-exécution.
            ecartHT = totalDevis - p.TotalHT, ecartPct = totalDevis > 0 ? Math.Round((totalDevis - p.TotalHT) / totalDevis * 100, 1) : (decimal?)null,
            creePar = p.CreePar, creeLe = p.CreatedAt, valideeLe = p.ValideeLe, valideePar = p.ValideePar,
            peutModifier = PeutModifier(user) && !supprime, peutValider = PeutValider(user) && !supprime, typesAncrage = SystemesAncrage.Torons,
            fichiersLus = dalles.Any(d => d.AdaptPreExecution is not null), parPoutres = p.ParPoutres, coefficientPoutre = p.CoefficientPoutre,
            devis = devis is null ? null : new { id = devis.Id, numero = devis.Numero, version = devis.Version, totalHT = devis.TotalHT, surfaceTotale = devis.SurfaceTotale },
            lignes = p.Lignes.OrderBy(l => l.Ordre).Select(l =>
            {
                var d = lignesDevis.FirstOrDefault(x => x.DalleId == l.DalleId);
                return new
                {
                    id = l.Id, dalleId = l.DalleId, reference = l.Reference, emplacement = l.Emplacement, surface = l.Surface, surfaceSaisie = l.SurfaceSaisie,
                    surfaceDalle = dalles.FirstOrDefault(x => x.Id == l.DalleId)?.Surface ?? l.Surface,
                    ratioActif = l.RatioActif, ratioPassif = l.RatioPassif, prixM2 = l.PrixM2, montantHT = l.MontantHT,
                    systemes = l.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
                    poutres = SaisiePoutres.Vue(l.Poutres),
                    devis = d is null ? null : new
                    {
                        poutres = SaisiePoutres.Vue(d.Poutres),
                        surface = d.Surface, ratioActif = d.RatioActif, ratioPassif = d.RatioPassif, prixM2 = d.PrixM2, montantHT = d.MontantHT,
                        systemes = d.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages, gaine = s.Gaine }),
                    },
                    ecart = ecarts[l.DalleId].Ecart,
                };
            }),
        };
    }
}
