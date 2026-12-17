using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>Demandes de devis, réclamations et suivi des impayés, pour les états de synthèse (décidés le 2026-12-17).</summary>
public class SyntheseCommercial(CommercialDbContext db) : ISyntheseCommercial
{
    /// <summary>Libellés des étapes d'une réclamation.</summary>
    public static readonly IReadOnlyDictionary<string, string> LibellesEtapes = new Dictionary<string, string>
    {
        [EtapesReclamation.Identification] = "Identification", [EtapesReclamation.Traitement] = "Traitement", [EtapesReclamation.Verification] = "Vérification",
        [EtapesReclamation.Analyse] = "Analyse", [EtapesReclamation.Cloturee] = "Clôturée",
    };

    private static DateTime? Debut(DateOnly? d) => d is { } x ? x.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : null;
    private static DateTime? Fin(DateOnly? d) => d is { } x ? x.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : null;

    public async Task<IReadOnlyList<DemandeDevisSynthese>> DemandesDevisAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct = default)
    {
        var (debut, fin) = (Debut(du), Fin(au));
        var demandes = await (from d in db.DemandesDevis.AsNoTracking()
                              join f in db.Fiches.AsNoTracking() on d.FicheId equals f.Id
                              where (string.IsNullOrEmpty(entite) || d.Entite == entite) && (debut == null || d.CreatedAt >= debut) && (fin == null || d.CreatedAt < fin)
                              orderby d.CreatedAt
                              select new { d, f.RaisonSociale, f.PartenaireId }).ToListAsync(ct);
        var seuil = await ServiceDemandesDevis.SeuilAsync(db, ct);
        var maintenant = DateTime.UtcNow;
        return demandes.Select(x => new DemandeDevisSynthese(x.d.Id, x.d.Code, x.d.Entite, x.d.CreatedAt, x.d.Libelle, x.RaisonSociale, x.PartenaireId, x.d.CommercialNom,
            x.d.CommercialId, x.d.Surface, x.d.Statut, StatutsDemandeDevis.Labels.GetValueOrDefault(x.d.Statut, x.d.Statut), x.d.DecideLe, x.d.DecideParNom,
            x.d.ProjetId, x.d.ProjetCode, x.d.EstimationHT, DelaisDemandes.EnRetard(x.d.Statut, x.d.CreatedAt, seuil, maintenant))).ToList();
    }

    public async Task<IReadOnlyList<ReclamationSynthese>> ReclamationsAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct = default)
    {
        var liste = await (from r in db.Reclamations.AsNoTracking()
                           join f in db.Fiches.AsNoTracking() on r.FicheId equals f.Id
                           where (string.IsNullOrEmpty(entite) || r.Entite == entite) && (du == null || r.DateReception >= du) && (au == null || r.DateReception <= au)
                           orderby r.DateReception, r.Numero
                           select new { r, f.RaisonSociale, f.PartenaireId }).ToListAsync(ct);
        return liste.Select(x => new ReclamationSynthese(x.r.Id, x.r.Numero, x.r.Entite, x.r.DateReception, x.RaisonSociale, x.PartenaireId, x.r.ProjetId, x.r.Projet,
            x.r.Description, x.r.Etape, LibellesEtapes.GetValueOrDefault(x.r.Etape, x.r.Etape), x.r.ResponsableNom, x.r.Echeance, x.r.NombreRelances, x.r.ClotureeLe)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, SuiviImpayeSynthese>> SuivisImpayesAsync(IReadOnlyCollection<Guid> encaissementIds, CancellationToken ct = default)
    {
        var ids = encaissementIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, SuiviImpayeSynthese>();
        var suivis = await db.SuivisImpayes.AsNoTracking().Where(s => ids.Contains(s.EncaissementId)).OrderBy(s => s.CreatedAt).ToListAsync(ct);
        return suivis.GroupBy(s => s.EncaissementId).ToDictionary(g => g.Key, g => new SuiviImpayeSynthese(g.Count(), g.Last().CreatedAt, g.Last().Commentaire));
    }
}
