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

/// <summary>Dalle à valider, avec les montants vus à l'écran.</summary>
public record DepassementVu(Guid DalleId, decimal MontantDevis, decimal MontantPreExecution);
public record AccordInput(List<DepassementVu>? Dalles, string? Commentaire);

/// <summary>
/// Comparaison du devis validé à la pré-exécution (décidé le 2026-12-17, sans la commande usine depuis le 2026-12-22) :
/// surface, ratios, torons, ancrages, prix et montant par dalle et pour le projet, motif tracé sur chaque écart.
/// Une dalle plus chère que le devis attend un accord avant l'exécution (2026-12-25, voir <see cref="Depassements"/>).
/// Montrée dans le seul onglet « Pré-exécution » de la fiche projet. Tous les écarts affichés valent devis moins pré-exécution.
/// </summary>
public static class ComparaisonEndpoints
{
    public const int MotifMax = 1000;

    /// <summary>Donner l'accord sur un dépassement ; les mêmes personnes sont prévenues qu'il est attendu.</summary>
    internal static bool PeutValider(ClaimsPrincipal user) => user.AUnRole(Policies.RolesValidationDepassement);
    /// <summary>Prévenus de l'accord : ceux qui valident les fichiers des dalles sans pouvoir le donner eux-mêmes, donc les ingénieurs.</summary>
    internal static bool SuitAccords(ClaimsPrincipal user) => !PeutValider(user) && user.AUnRole(Policies.RolesValidationFichiersDalle);
    internal static bool PeutMotiver(ClaimsPrincipal user) => user.AUnRole(Policies.RolesMotifEcart);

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
            if (r is null) return DevisEndpoints.Conflit("Ce projet n'a pas de devis validé à comparer à la pré-exécution.");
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

        // Accord sur une ou plusieurs dalles plus chères que le devis : toutes ou aucune, sur les montants vus à l'écran.
        g.MapPost("/depassements/valider", async (Guid projetId, AccordInput input, ControleEcarts controle, DevisDbContext db, ClaimsPrincipal user) =>
        {
            if (!PeutValider(user)) return Results.Forbid();
            var vues = (input.Dalles ?? []).DistinctBy(d => d.DalleId).ToList();
            if (vues.Count == 0) return DevisEndpoints.Conflit("Choisissez au moins une dalle à valider.");
            var commentaire = string.IsNullOrWhiteSpace(input.Commentaire) ? null : input.Commentaire.Trim();
            if (commentaire?.Length > MotifMax) return DevisEndpoints.Conflit($"Le commentaire ne dépasse pas {MotifMax} caractères.");
            var r = await controle.ComparerAsync(projetId);
            if (r is null) return DevisEndpoints.Conflit("Ce projet n'a pas de devis validé à comparer à la pré-exécution.");
            if (r.Projet.Supprime) return DevisEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var dalles = vues.Select(v => (Vue: v, Dalle: r.Comparaison.Dalles.FirstOrDefault(d => d.DalleId == v.DalleId))).ToList();
            var refus = dalles.Select(x => Depassements.RefusValider(x.Dalle, x.Vue.MontantDevis, x.Vue.MontantPreExecution)).OfType<string>().ToList();
            if (refus.Count > 0) return DevisEndpoints.Conflit(string.Join(" ", refus));
            // Une dalle validée entre-temps aux mêmes montants garde son accord.
            foreach (var d in dalles.Select(x => x.Dalle!).Where(d => Depassements.Valable(r.Accords, d) is null))
                db.AccordsDepassement.Add(new AccordDepassement
                {
                    ProjetId = projetId, DalleId = d.DalleId, MontantDevis = d.Devis!.MontantHT, MontantPreExecution = d.PreExecution!.MontantHT,
                    ValideParId = user.UserId(), ValidePar = user.UserName(), Commentaire = commentaire,
                });
            await db.SaveChangesAsync();
            return Results.Ok(Vue((await controle.ComparerAsync(projetId))!, user));
        });

        // Cloche, sept derniers jours : dépassements qui attendent un accord, pour qui peut le donner ; accords donnés, pour les ingénieurs.
        // Jamais de montant dans un avis.
        app.MapGet("/api/notifications/ecarts", async (DateTime? depuis, DevisDbContext db, IProjetsLookup projets, IDevisLookup devis, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            var plancher = maintenant.AddDays(-7);
            var apres = depuis is DateTime dt && dt.ToUniversalTime() > plancher ? dt.ToUniversalTime() : plancher;
            var avis = PeutValider(user) ? await AValiderAsync(db, apres) : SuitAccords(user) ? await AccordsDonnesAsync(db, projets, devis, user, apres) : [];
            var fiches = new Dictionary<Guid, ProjetResume?>();
            var items = new List<object>();
            foreach (var a in avis.OrderByDescending(a => a.Le).Take(50))
            {
                if (!fiches.TryGetValue(a.ProjetId, out var p)) fiches[a.ProjetId] = p = await projets.ProjetAsync(a.ProjetId, avecDalles: true);
                if (p is null || p.Supprime || p.Dalles.FirstOrDefault(d => d.Id == a.DalleId) is not { } dalle) continue;
                items.Add(new
                {
                    id = a.Id, genre = a.Genre, le = a.Le, titre = NomDalle.Titre(dalle.Reference, dalle.Emplacement, p.Libelle), texte = a.Texte, par = a.Par,
                    lien = $"/projets/{p.Id}#preexecution", projetId = p.Id, dalleId = dalle.Id,
                });
            }
            return Results.Ok(new { maintenant, items });
        }).WithTags("Tableau de bord").RequireAuthorization();
    }

    private record Avis(string Id, string Genre, DateTime Le, Guid ProjetId, Guid DalleId, string Texte, string? Par);

    private static async Task<List<Avis>> AValiderAsync(DevisDbContext db, DateTime apres)
    {
        var ecarts = (await db.EcartsExecution.AsNoTracking().Where(e => e.Actif && e.Source == SourcesExecution.PreExecution && e.Nature == NaturesEcart.Prix
            && e.DalleId != Guid.Empty && e.DetecteLe > apres && e.ValeurExecution > e.ValeurDevis).ToListAsync()).Where(e => e.Hausse).ToList();
        var ids = ecarts.Select(e => e.ProjetId).Distinct().ToList();
        var accords = (await db.AccordsDepassement.AsNoTracking().Where(a => ids.Contains(a.ProjetId)).ToListAsync()).ToLookup(a => a.ProjetId);
        return ecarts.Where(e => Depassements.Valable(accords[e.ProjetId], e.DalleId, e.ValeurDevis, e.ValeurExecution) is null)
            .Select(e => new Avis($"{e.Id:N}-ecart-{e.DetecteLe.Ticks}", "alerte", e.DetecteLe, e.ProjetId, e.DalleId,
                "Plus chère que le devis en pré-exécution : votre accord est attendu.", null)).ToList();
    }

    /// <summary>Accords encore valables, sauf ceux de la personne. Un ingénieur n'est prévenu que pour ses projets, d'étude ou d'exécution, et les projets de ses devis.</summary>
    private static async Task<List<Avis>> AccordsDonnesAsync(DevisDbContext db, IProjetsLookup projets, IDevisLookup devis, ClaimsPrincipal user, DateTime apres)
    {
        var moi = user.UserId();
        var accords = (await db.AccordsDepassement.AsNoTracking().Where(a => a.CreatedAt > apres).ToListAsync())
            .GroupBy(a => (a.ProjetId, a.DalleId)).Select(g => g.MaxBy(a => a.CreatedAt)!).Where(a => a.ValideParId != moi).ToList();
        if (user.IsInRole(Roles.Ingenieur) && !user.IsInRole(Roles.IngenieurChef))
        {
            var sesProjets = await projets.SuivisAsync(moi);
            var sesDevis = await devis.ProjetsDeLIngenieurAsync(moi);
            accords = accords.Where(a => sesProjets.Contains(a.ProjetId) || sesDevis.Contains(a.ProjetId)).ToList();
        }
        var ids = accords.Select(a => a.DalleId).ToList();
        var ecarts = (await db.EcartsExecution.AsNoTracking().Where(e => e.Actif && e.Nature == NaturesEcart.Prix && ids.Contains(e.DalleId)).ToListAsync()).ToLookup(e => e.DalleId);
        return accords.Where(a => ecarts[a.DalleId].Any(e => e.ProjetId == a.ProjetId && Depassements.Valable([a], a.DalleId, e.ValeurDevis, e.ValeurExecution) is not null))
            .Select(a => new Avis($"{a.Id:N}-accord", "accord", a.CreatedAt, a.ProjetId, a.DalleId, "Dépassement du devis validé : la dalle n'est plus retenue avant l'exécution.", a.ValidePar)).ToList();
    }

    private static object Vue(ControleEcarts.Resultat r, ClaimsPrincipal user)
    {
        var c = r.Comparaison;
        object Mesure(MesureDalle m) => new { surface = m.Surface, ratioActif = m.RatioActif, torons = m.Torons, prixM2 = m.PrixM2, montantHT = m.MontantHT, ratioPassif = m.RatioPassif, ancrages = m.Ancrages, poids = m.Poids };
        object Ancrages(IReadOnlyList<EcartAncrages> l) => l.Select(a => new { torons = a.Torons, devis = a.Devis, preExecution = a.PreExecution });
        var aValider = Depassements.AValider(c, r.Accords);
        object Accord(AccordDepassement a) => new { id = a.Id, par = a.ValidePar, le = a.CreatedAt, commentaire = a.Commentaire, montantDevis = a.MontantDevis, montantPreExecution = a.MontantPreExecution };
        object Ecart(EcartExecution e) => new
        {
            id = e.Id, dalleId = e.DalleId == Guid.Empty ? (Guid?)null : e.DalleId, nature = e.Nature, natureLabel = NaturesEcart.Label(e.Nature),
            source = e.Source, sourceLabel = SourcesExecution.Label(e.Source), valeurDevis = e.ValeurDevis, valeurPreExecution = e.ValeurExecution, ecart = e.ValeurDevis - e.ValeurExecution,
            hausse = e.Hausse, justifie = e.Justifie, detecteLe = e.DetecteLe,
            motifs = e.Motifs.OrderByDescending(m => m.Le).Select(m => new { le = m.Le, par = m.Par, texte = m.Texte, valeurDevis = m.ValeurDevis, valeurPreExecution = m.ValeurExecution }),
        };
        var actifs = r.Ecarts.Where(e => e.Actif).ToList();
        return new
        {
            disponible = true, parPoutres = r.Devis.ParPoutres,
            devis = new { id = r.Devis.Id, numero = r.Devis.Numero, version = r.Devis.Version },
            preExecution = r.Pre is null ? null : new { etat = r.Pre.Etat },
            peutMotiver = PeutMotiver(user) && !r.Projet.Supprime,
            peutValider = PeutValider(user) && !r.Projet.Supprime,
            depassementsAValider = aValider.Count,
            dalles = c.Dalles.Select(d => new
            {
                dalleId = d.DalleId, reference = d.Reference, emplacement = d.Emplacement,
                devis = d.Devis is null ? null : Mesure(d.Devis), preExecution = d.PreExecution is null ? null : Mesure(d.PreExecution),
                ecart = d.Ecart is { } x ? Mesure(x) : null, hausse = d.Hausse, ancrages = Ancrages(d.AncragesQuiDifferent),
                // Dépassement (2026-12-25) : à valider avant l'exécution, ou l'accord qui le couvre ; les accords passés restent lisibles.
                aValider = aValider.Contains(d.DalleId), accord = d.Hausse && Depassements.Valable(r.Accords, d) is { } a ? Accord(a) : null,
                accords = r.Accords.Where(x => x.DalleId == d.DalleId).OrderByDescending(x => x.CreatedAt).Select(Accord),
                ecarts = actifs.Where(e => e.DalleId == d.DalleId).Select(Ecart),
            }),
            total = c.TotalDevis is null ? null : new
            {
                devis = Mesure(c.TotalDevis), preExecution = Mesure(c.TotalPreExecution!), ecart = Mesure(c.EcartTotal!), hausse = c.Hausse, ancrages = Ancrages(c.AncragesQuiDifferent),
                ecarts = actifs.Where(e => e.DalleId == Guid.Empty).Select(Ecart),
            },
            // Écarts disparus qui portaient un motif : gardés pour l'historique.
            historique = r.Ecarts.Where(e => !e.Actif && e.Motifs.Count > 0).Select(Ecart),
        };
    }
}
