using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Demandes de devis (décidées le 2026-12-14) : qui les voit, seuil d'alerte de réponse et estimation indicative du montant.
/// <list type="bullet">
/// <item>qui décide (chef de projet, direction) voit toutes les demandes ; le technico-commercial, limité à son portefeuille, voit celles dont il est
/// le commercial ou qu'il a créées ; les autres fonctions commerciales qui ont le droit les voient toutes ;</item>
/// <item>un compte limité à une société ne voit que les demandes de sa société ;</item>
/// <item>les devis de référence sont lus par <see cref="IDevisLookup"/>, leur activité et leur type de construction par <see cref="IProjetsLookup"/>.</item>
/// </list>
/// </summary>
public class ServiceDemandesDevis(CommercialDbContext db, IDevisLookup devis, IProjetsLookup projets)
{
    public static bool PeutDecider(ClaimsPrincipal u) => u.Peut(Droits.DemandesDevisDecision);

    public static bool PeutCreer(ClaimsPrincipal u) => u.Peut(Droits.ComDemandesDevis, Droits.Modification);

    public IQueryable<DemandeDevis> Visibles(ClaimsPrincipal u)
    {
        var q = db.DemandesDevis.AsQueryable();
        if (u.EntiteImposee() is { } e) q = q.Where(d => d.Entite == e);
        if (PeutDecider(u)) return q;
        if (!u.Peut(Droits.ComDemandesDevis)) return q.Where(_ => false);
        var moi = u.UserId();
        return Perimetre.LimiteAuPortefeuille(u) ? q.Where(d => d.CommercialId == moi || d.CreeParId == moi) : q;
    }

    /// <summary>Seuil d'alerte de réponse en jours (paramètre du chef de projet), 3 par défaut.</summary>
    public static async Task<int> SeuilAsync(CommercialDbContext db, CancellationToken ct = default)
    {
        var valeur = await db.Parametres.AsNoTracking().Where(p => p.Cle == ClesParametre.JoursReponseDemandeDevis).Select(p => p.Valeur).FirstOrDefaultAsync(ct);
        return int.TryParse(valeur, out var j) && j > 0 ? j : DelaisDemandes.SeuilParDefaut;
    }

    /// <summary>Estimation indicative d'après les devis validés des 12 derniers mois (règle dans <see cref="EstimationDevis"/>).</summary>
    public async Task<Estimation> EstimerAsync(decimal surface, string typeConstruction, IReadOnlyList<string> activites, CancellationToken ct = default)
    {
        var maintenant = DateTime.UtcNow;
        var valides = await devis.ValidesDepuisAsync(maintenant.AddMonths(-EstimationDevis.Mois), ct);
        var resumes = valides.Count == 0 ? new Dictionary<Guid, ProjetResume>() : await projets.ProjetsAsync(valides.Select(v => v.ProjetId).Distinct(), ct);
        var references = valides.Where(v => resumes.ContainsKey(v.ProjetId) && !resumes[v.ProjetId].Supprime)
            .Select(v => new ReferencePrix(resumes[v.ProjetId].Activite, resumes[v.ProjetId].TypeConstruction, v.ValideLe, v.NetHT, v.Surface));
        return EstimationDevis.Estimer(surface, typeConstruction, activites, references, maintenant);
    }

    /// <summary>Garde l'estimation avec la demande.</summary>
    public static void Retenir(DemandeDevis d, Estimation e)
    {
        d.EstimationHT = e.MontantHT;
        d.EstimationTTC = e.MontantTTC;
        d.EstimationDevis = e.Devis;
        d.Estimations = e.Activites.Select(a => new EstimationActiviteDemande { Activite = a.Activite, Base = a.Base, Devis = a.Devis, PrixM2 = a.PrixM2, MontantHT = a.MontantHT }).ToList();
    }
}

/// <summary>
/// Tâche de fond, toutes les heures : une demande de devis en attente depuis plus que le seuil (paramètre du chef de projet) envoie un avis
/// « en retard » dans la cloche de qui décide des demandes, une seule fois par demande.
/// </summary>
public class AlerteDemandesDevis(CommercialDbContext db, ServiceAvis avis)
{
    /// <returns>Nombre de demandes signalées par cette exécution.</returns>
    public async Task<int> ExecuterAsync()
    {
        var ct = CancellationToken.None;
        var seuil = await ServiceDemandesDevis.SeuilAsync(db, ct);
        var maintenant = DateTime.UtcNow;
        var limite = maintenant.AddDays(-seuil);
        var enRetard = await db.DemandesDevis.AsNoTracking()
            .Where(d => d.Statut == StatutsDemandeDevis.EnAttente && d.AlerteRetardLe == null && d.CreatedAt < limite)
            .Select(d => new { d.Id, d.Code, d.Entite, d.FicheId, d.Libelle, d.CreatedAt }).ToListAsync(ct);
        var signalees = 0;
        foreach (var d in enRetard)
        {
            // Mise à jour conditionnelle : une seule exécution prend la demande et avertit.
            var pris = await db.DemandesDevis.Where(x => x.Id == d.Id && x.AlerteRetardLe == null && x.Statut == StatutsDemandeDevis.EnAttente)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.AlerteRetardLe, maintenant), ct);
            if (pris == 0) continue;
            signalees++;
            var client = await db.Fiches.AsNoTracking().Where(f => f.Id == d.FicheId).Select(f => f.RaisonSociale).FirstOrDefaultAsync(ct) ?? "";
            var jours = (int)Math.Floor((maintenant - d.CreatedAt).TotalDays);
            await avis.AvertirDetenteursAsync(Droits.DemandesDevisDecision, GenresAvis.Alerte, $"Demande de devis en retard : {d.Code}",
                $"{client} · {d.Libelle} : en attente depuis {jours} jours (seuil de {seuil} jours).", $"/demandes-devis/{d.Id}", d.Entite, null, ct: ct);
        }
        return signalees;
    }
}
