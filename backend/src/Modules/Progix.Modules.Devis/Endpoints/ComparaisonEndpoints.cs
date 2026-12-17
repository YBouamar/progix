using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

/// <param name="DalleId">Dalle de l'écart ; absente pour le total du projet.</param>
public record MotifEcartInput(Guid? DalleId, string? Nature, string? Motif);

/// <summary>
/// Comparaison du devis validé à l'exécution (décidé le 2026-12-17) : torons, surface et prix par dalle et pour le projet,
/// hausses de prix signalées, motif tracé sur chaque écart. Montrée dans les onglets « Pré-exécution » et « Dalles et suivi » de la fiche projet.
/// </summary>
public static class ComparaisonEndpoints
{
    public const int MotifMax = 1000;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Avis au chef de projet : la validation technique est la sienne (le directeur l'a aussi).</summary>
    internal static bool RecoitAvis(ClaimsPrincipal user) => Policies.RolesDirection.Any(user.IsInRole);
    internal static bool PeutMotiver(ClaimsPrincipal user) => Policies.RolesMotifEcart.Any(user.IsInRole);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Les montants ne se montrent qu'aux rôles qui voient les devis.
        var g = app.MapGroup("/api/devis/projet/{projetId:guid}/comparaison").WithTags("Devis").RequireAuthorization(Policies.Devis);

        g.MapGet("/", async (Guid projetId, ControleEcarts controle, ClaimsPrincipal user) =>
        {
            var r = await controle.ComparerAsync(projetId);
            if (r is null) return Results.Ok(new { disponible = false });
            return Results.Ok(Vue(r, user));
        });

        g.MapPost("/motifs", async (Guid projetId, MotifEcartInput input, ControleEcarts controle, DevisDbContext db, ClaimsPrincipal user) =>
        {
            if (!PeutMotiver(user)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Motif)) return DevisEndpoints.Conflit("Le motif est obligatoire.");
            if (input.Motif.Trim().Length > MotifMax) return DevisEndpoints.Conflit($"Le motif ne dépasse pas {MotifMax} caractères.");
            var r = await controle.ComparerAsync(projetId);
            if (r is null) return DevisEndpoints.Conflit("Ce projet n'a pas de devis validé à comparer à l'exécution.");
            if (r.Projet.Supprime) return DevisEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var dalle = input.DalleId ?? Guid.Empty;
            var ecart = r.Ecarts.FirstOrDefault(e => e.DalleId == dalle && e.Nature == input.Nature && e.Actif);
            if (ecart is null) return DevisEndpoints.Conflit("Cet écart n'existe plus : la comparaison a changé, rechargez la page.");
            var suivi = await db.EcartsExecution.FirstAsync(e => e.Id == ecart.Id);
            // Le motif garde les valeurs de l'écart qu'il explique : il ne couvre plus un écart qui change ensuite.
            suivi.Motifs.Add(new MotifEcart { Le = DateTime.UtcNow, Par = user.UserName(), Texte = input.Motif.Trim(), ValeurDevis = suivi.ValeurDevis, ValeurExecution = suivi.ValeurExecution });
            suivi.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(Vue((await controle.ComparerAsync(projetId))!, user));
        });

        // Avis du chef de projet : hausses de prix sans motif, apparues dans les sept derniers jours (cloche de l'en-tête).
        app.MapGet("/api/notifications/ecarts", async (DateTime? depuis, DevisDbContext db, IProjetsLookup projets, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            if (!RecoitAvis(user)) return Results.Ok(new { maintenant, items = Array.Empty<object>() });
            var plancher = maintenant.AddDays(-7);
            var apres = depuis is DateTime dt && dt.ToUniversalTime() > plancher ? dt.ToUniversalTime() : plancher;
            var ecarts = (await db.EcartsExecution.AsNoTracking()
                    .Where(e => e.Actif && e.Nature == NaturesEcart.Prix && e.DetecteLe > apres && e.ValeurExecution > e.ValeurDevis).ToListAsync())
                .Where(e => e.ASignaler).ToList();
            var fiches = await projets.ProjetsAsync(ecarts.Select(e => e.ProjetId).Distinct());
            var items = ecarts.Where(e => fiches.TryGetValue(e.ProjetId, out var p) && !p.Supprime)
                .OrderByDescending(e => e.DetecteLe).Take(50).Select(e =>
                {
                    var p = fiches[e.ProjetId];
                    var quoi = e.DalleId == Guid.Empty ? "Total du projet" : "Une dalle";
                    return new
                    {
                        id = $"{e.Id:N}-ecart-{e.DetecteLe.Ticks}", genre = "alerte", le = e.DetecteLe, titre = $"{p.Code} · {p.Libelle}",
                        texte = $"{quoi} : l'exécution ({SourcesExecution.Label(e.Source)}) dépasse le devis de {(e.ValeurExecution - e.ValeurDevis).ToString("N2", Fr)} DH HT. Ajoutez un motif.",
                        par = (string?)null, lien = $"/projets/{p.Id}#{(e.Source == SourcesExecution.PreExecution ? "preexecution" : "dalles")}",
                    };
                });
            return Results.Ok(new { maintenant, items });
        }).WithTags("Tableau de bord").RequireAuthorization();
    }

    private static object Vue(ControleEcarts.Resultat r, ClaimsPrincipal user)
    {
        var c = r.Comparaison;
        object Mesure(MesureDalle m) => new { surface = m.Surface, torons = m.Torons, montantHT = m.MontantHT };
        object Ecart(EcartExecution e) => new
        {
            id = e.Id, dalleId = e.DalleId == Guid.Empty ? (Guid?)null : e.DalleId, nature = e.Nature, natureLabel = NaturesEcart.Label(e.Nature),
            source = e.Source, valeurDevis = e.ValeurDevis, valeurExecution = e.ValeurExecution, ecart = e.ValeurExecution - e.ValeurDevis,
            hausse = e.Hausse, justifie = e.Justifie, aSignaler = e.ASignaler, detecteLe = e.DetecteLe,
            motifs = e.Motifs.OrderByDescending(m => m.Le).Select(m => new { le = m.Le, par = m.Par, texte = m.Texte, valeurDevis = m.ValeurDevis, valeurExecution = m.ValeurExecution }),
        };
        var actifs = r.Ecarts.Where(e => e.Actif).ToList();
        return new
        {
            disponible = true,
            devis = new { id = r.Devis.Id, numero = r.Devis.Numero, version = r.Devis.Version },
            preExecution = r.Pre is null ? null : new { etat = r.Pre.Etat },
            peutMotiver = PeutMotiver(user) && !r.Projet.Supprime,
            hausses = actifs.Count(e => e.ASignaler),
            dalles = c.Dalles.Select(d => new
            {
                dalleId = d.DalleId, reference = d.Reference, emplacement = d.Emplacement, source = d.Source,
                devis = d.Devis is null ? null : Mesure(d.Devis), execution = d.Execution is null ? null : Mesure(d.Execution),
                ecartPrix = d.EcartPrix, ecartTorons = d.EcartTorons, ecartSurface = d.EcartSurface, hausse = d.Hausse,
                ecarts = actifs.Where(e => e.DalleId == d.DalleId).Select(Ecart),
            }),
            total = c.TotalDevis is null ? null : new
            {
                devis = Mesure(c.TotalDevis), execution = Mesure(c.TotalExecution!), hausse = c.Hausse,
                ecarts = actifs.Where(e => e.DalleId == Guid.Empty).Select(Ecart),
            },
            // Écarts disparus qui portaient un motif : gardés pour l'historique.
            historique = r.Ecarts.Where(e => !e.Actif && e.Motifs.Count > 0).Select(Ecart),
        };
    }
}
