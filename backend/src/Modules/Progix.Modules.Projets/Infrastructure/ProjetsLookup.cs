using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets;

public class ProjetsLookup(ProjetsDbContext db, IDevisLookup devis, IUtilisateursLookup utilisateurs, IPortefeuilleCommercial portefeuille, IContratsProjet contrats) : IProjetsLookup, IProjetsStatut
{
    public async Task<string?> ModifierSurfaceDalleAsync(Guid projetId, Guid dalleId, decimal surface, CancellationToken ct = default)
    {
        var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projetId, ct);
        var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == dalleId && x.ProjetId == projetId, ct);
        if (projet is null || d is null) return "Dalle introuvable dans ce projet.";
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        surface = Math.Round(surface, 2);
        if (surface <= 0) return $"Dalle {projet.Code}-{d.Suffixe} : la surface doit être supérieure à 0.";
        if (surface == d.Surface) return null;
        // Même règle que sur la fiche des dalles : une surface chiffrée dans un devis envoyé, expiré ou validé impose d'abord une nouvelle version de ce devis.
        if (await devis.DevisSurAutreSurfaceAsync(d.Id, surface, ct) is { } engage)
            return $"Dalle {projet.Code}-{d.Suffixe} : sa surface est chiffrée dans le devis {engage}. Créez d'abord une nouvelle version de ce devis.";
        d.Surface = surface;
        d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public Task PasserEnEtudeAsync(Guid projetId, CancellationToken ct = default) => Changer(projetId, StatutsProjet.Cree, StatutsProjet.EnEtude, ct);

    /// <summary>Un projet dont le démarrage a été forcé (2026-12-17) reste en étude : le forçage ne dépend pas du devis.</summary>
    public Task RevenirCreeAsync(Guid projetId, CancellationToken ct = default) =>
        db.Projets.Where(p => p.Id == projetId && p.Statut == StatutsProjet.EnEtude && p.DemarrageForceLe == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, StatutsProjet.Cree).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    public async Task ContratsModifiesAsync(Guid projetId, CancellationToken ct = default)
    {
        var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == projetId, ct);
        if (p is null || p.Statut == StatutsProjet.Termine) return;
        var faites = await db.Dalles.Where(d => d.ProjetId == projetId).Select(d => d.EtapesFaites).ToListAsync(ct);
        var demarre = p.DemarrageForceLe != null || faites.Any(f => f > 0) || (await devis.ValidesAsync(projetId, ct)).Count > 0;
        var statut = StatutsProjet.Calculer(demarre, await contrats.ActifAsync(projetId, ct), faites);
        if (statut == p.Statut) return;
        p.Statut = statut;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public Task ReprendreContratsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
        db.Projets.Where(p => projetIds.Contains(p.Id) && (p.Statut == StatutsProjet.Cree || p.Statut == StatutsProjet.EnEtude))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, StatutsProjet.EnRealisation).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    private Task Changer(Guid id, string de, string vers, CancellationToken ct) =>
        db.Projets.Where(p => p.Id == id && p.Statut == de)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, vers).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    public async Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        // Commandes usine non annulées : surface saisie, portée par le bon de livraison.
        var cmds = avecDalles
            ? await (from c in db.CommandesUsine.AsNoTracking() join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                     where d.ProjetId == id && c.AnnuleeLe == null select c).ToListAsync(ct)
            : [];
        var commandes = cmds.Where(c => c.Surface != null).GroupBy(c => c.DalleId).ToDictionary(g => g.Key, g => (decimal?)g.Sum(c => c.Surface));
        var dalles = avecDalles
            ? (await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync(ct))
                .Select(d => new DalleResume(d.Id, $"{p.Code}-{d.Suffixe}",
                    string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau) }.Where(s => !string.IsNullOrWhiteSpace(s))), d.Surface, d.EtapesFaites, d.Conforme,
                    ResumeAdapt(d.Adapt, d.AncragesParTendon), commandes.GetValueOrDefault(d.Id), d.DoublerAncrages,
                    ResumeAdapt(d.AdaptPreExecution, d.AncragesParTendon))).ToList()
            : [];
        var activite = p.Activite == Activites.PostTension ? null : await db.Activites.AsNoTracking().Where(a => a.Code == p.Activite).Select(a => new { a.Libelle, a.Prestation }).FirstOrDefaultAsync(ct);
        return Resume(p, dalles, await db.Dalles.AnyAsync(d => d.ProjetId == id && d.EtapesFaites >= Etapes.ReceptionCoffrage, ct), activite?.Libelle, activite?.Prestation == true);
    }

    /// <summary>Données ADAPT reprises par les devis et la pré-exécution : ancrages = tendons × ancrages par tendon de la dalle (1, ou 2 si elle les double).</summary>
    private static AdaptResume? ResumeAdapt(AdaptDalle? a, int parTendon) => a is null ? null
        : new AdaptResume(a.RatioActif, a.RatioPassif, a.Systemes.Select(s => new SystemeAdaptResume(s.Torons, s.Ancrages * parTendon, s.LongueurGaines)).ToList(), a.AvecPt, a.AvecRebar, a.AvecPt ? a.SurfacePlancher : null);

    public async Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default)
    {
        var rows = await db.ProjetPartenaires.AsNoTracking().Where(x => x.ProjetId == projetId).OrderBy(x => x.CreatedAt).ToListAsync(ct);
        return RolesPartenaire.All.SelectMany(r => rows.Where(x => x.Role == r.Code).Select(x => new Intervenant(r.Code, r.Label, x.PartenaireId))).ToList();
    }

    public Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default) =>
        PerimetreChantier.Projets(db, userId).AnyAsync(p => p == projetId, ct);

    public async Task<bool> ConcerneCommercialAsync(Guid projetId, Guid userId, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().Where(x => x.Id == projetId).Select(x => new { x.CommercialId, x.ClientId, x.Entite }).FirstOrDefaultAsync(ct);
        // Projet inexistant : le point d'accès répond lui-même qu'il n'existe pas.
        if (p is null) return true;
        if (p.CommercialId == userId) return true;
        if (PerimetreCommercial.Concerne(p.ClientId, p.Entite, await portefeuille.ClientsAsync(userId, ct))) return true;
        return (await devis.ProjetsDuCommercialAsync(userId, ct)).Contains(projetId);
    }

    public async Task<IReadOnlyList<ProjetResume>> ParClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var ids = await db.Projets.AsNoTracking().Where(p => p.ClientId == clientId && !p.Supprime).OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code).Select(p => p.Id).ToListAsync(ct);
        var liste = new List<ProjetResume>();
        foreach (var id in ids)
            if (await ProjetAsync(id, avecDalles: true, ct) is { } p) liste.Add(p);
        return liste;
    }

    public async Task<IReadOnlyDictionary<Guid, ProjetResume>> ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, ProjetResume>();
        var rows = await db.Projets.AsNoTracking().Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        var commences = (await db.Dalles.AsNoTracking().Where(d => liste.Contains(d.ProjetId) && d.EtapesFaites >= Etapes.ReceptionCoffrage).Select(d => d.ProjetId).Distinct().ToListAsync(ct)).ToHashSet();
        return rows.ToDictionary(p => p.Id, p => Resume(p, [], commences.Contains(p.Id)));
    }

    public async Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default) =>
        (await db.Projets.AsNoTracking().Where(p => !p.Supprime && !avecDevis.Contains(p.Id)).OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code)
            .Select(p => new { p, Dalles = db.Dalles.Count(d => d.ProjetId == p.Id), Surface = db.Dalles.Where(d => d.ProjetId == p.Id).Sum(d => (decimal?)d.Surface) ?? 0 }).ToListAsync(ct))
        .Select(x => new ProjetSansDevis(x.p.Id, x.p.Code, x.p.Libelle, x.p.Entite, x.p.ClientId, x.p.CommercialId, x.p.CommercialNom, x.Dalles, x.Surface, x.p.CreatedAt)).ToList();

    public async Task<IReadOnlyCollection<Guid>> DesClientsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken ct = default)
    {
        var ids = clientIds.ToList();
        return ids.Count == 0 ? [] : await db.Projets.AsNoTracking().Where(p => ids.Contains(p.ClientId)).Select(p => p.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default)
    {
        var like = $"%{texte.Trim()}%";
        return await db.Projets.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Libelle, like))
            .Select(p => p.Id).Take(200).ToListAsync(ct);
    }

    public async Task<PersonneAffectee?> IngenieurDevisAsync(Guid projetId, CancellationToken ct = default) =>
        await db.Affectations.AsNoTracking().Where(a => a.ProjetId == projetId && a.Fonction == Fonctions.IngenieurDevis && a.Fin == null)
            .OrderByDescending(a => a.Debut).ThenByDescending(a => a.CreatedAt).Select(a => new PersonneAffectee(a.UserId, a.UserNom)).FirstOrDefaultAsync(ct);

    /// <summary>Ingénieur choisi sur un devis : il devient l'ingénieur du devis du projet (décidé le 2026-12-14), lancé aujourd'hui.</summary>
    public async Task DefinirIngenieurDevisAsync(Guid projetId, Guid? userId, string? nom, CancellationToken ct = default)
    {
        if (!await db.Projets.AnyAsync(p => p.Id == projetId && !p.Supprime, ct)) return;
        var actives = await db.Affectations.Where(a => a.ProjetId == projetId && a.Fonction == Fonctions.IngenieurDevis && a.Fin == null).ToListAsync(ct);
        var (aClore, ajouter) = Fonctions.ChoixIngenieurDevis(actives, userId);
        var jour = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var a in aClore) { a.Fin = jour; a.UpdatedAt = DateTime.UtcNow; }
        if (ajouter && userId is Guid id)
            db.Affectations.Add(new Affectation { ProjetId = projetId, Fonction = Fonctions.IngenieurDevis, UserId = id, UserNom = nom ?? "", Debut = jour, Lancement = jour });
        if (aClore.Count > 0 || ajouter) await db.SaveChangesAsync(ct);
    }

    public async Task DefinirIngenieurDevisSiAbsentAsync(Guid projetId, Guid userId, string nom, DateOnly debut, CancellationToken ct = default)
    {
        if (!await db.Projets.AnyAsync(p => p.Id == projetId, ct)) return;
        if (await db.Affectations.AnyAsync(a => a.ProjetId == projetId && a.Fonction == Fonctions.IngenieurDevis, ct)) return;
        db.Affectations.Add(new Affectation { ProjetId = projetId, Fonction = Fonctions.IngenieurDevis, UserId = userId, UserNom = nom, Debut = debut, Lancement = debut });
        await db.SaveChangesAsync(ct);
    }

    public Task DefinirCommercialSiAbsentAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default) =>
        db.Projets.Where(p => p.Id == projetId && !p.CommercialRepris && p.CommercialId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommercialId, commercialId).SetProperty(p => p.CommercialNom, commercialNom).SetProperty(p => p.CommercialRepris, true), ct);

    /// <summary>
    /// Commercial du projet aligné sur celui de l'affaire liée (décision D2) : agit à chaque appel, contrairement à la reprise ci-dessus.
    /// Même contrôle que la fiche projet : une personne active de qualité commercial ; le commercial déjà en place reste accepté, même devenu inactif.
    /// </summary>
    public async Task<string?> DefinirCommercialAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default)
    {
        var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == projetId, ct);
        if (p is null) return "Projet introuvable.";
        if (p.Supprime) return "Un projet supprimé est en lecture seule.";
        if (p.CommercialId == commercialId)
        {
            if (p.CommercialRepris) return null;
            p.CommercialRepris = true;
        }
        else
        {
            var c = (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial, ct)).FirstOrDefault(u => u.Id == commercialId);
            if (c is null) return "Commercial introuvable ou inactif : le commercial d'un projet est une personne active de qualité commercial.";
            p.CommercialId = c.Id;
            p.CommercialNom = string.IsNullOrWhiteSpace(c.Nom) ? commercialNom.Trim() : c.Nom;
            p.CommercialRepris = true;
        }
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<IReadOnlyList<TypeConstructionResume>> TypesConstructionAsync(CancellationToken ct = default) =>
        await db.TypesConstruction.AsNoTracking().OrderBy(t => t.Ordre).Select(t => new TypeConstructionResume(t.Code, t.Libelle, t.Actif)).ToListAsync(ct);

    public async Task<IReadOnlyList<ActiviteResume>> ActivitesAsync(CancellationToken ct = default) =>
        await db.Activites.AsNoTracking().OrderBy(a => a.Ordre).Select(a => new ActiviteResume(a.Code, a.Libelle, a.Actif, a.Prestation)).ToListAsync(ct);

    /// <summary>Clients de tous les projets non supprimés : avec les types client, ils forment la liste des clients (BUSINESS_RULES 14).</summary>
    public async Task<IReadOnlyCollection<Guid>> ClientsDesProjetsAsync(CancellationToken ct = default) =>
        await db.Projets.AsNoTracking().Where(p => !p.Supprime).Select(p => p.ClientId).Distinct().ToListAsync(ct);

    public async Task<IReadOnlyCollection<Guid>> ProjetsDeActiviteAsync(string activite, CancellationToken ct = default) =>
        await db.Projets.AsNoTracking().Where(p => p.Activite == activite).Select(p => p.Id).ToListAsync(ct);

    public Task<bool> IngenieurEnChargeAsync(Guid projetId, Guid userId, CancellationToken ct = default) =>
        db.Affectations.AnyAsync(a => a.ProjetId == projetId && a.UserId == userId && a.Fin == null && a.Fonction == Fonctions.Ingenieur, ct);

    private static ProjetResume Resume(Projet p, IReadOnlyList<DalleResume> dalles, bool chantierCommence, string? libelleActivite = null, bool prestation = false) =>
        new(p.Id, p.Code, p.Libelle, p.Entite, p.ClientId, p.TypeConstruction, p.Supprime, dalles, p.Bloque, p.Ville,
            p.CommercialId, p.CommercialNom, TypesConstruction.Libelle(p.TypeConstruction), p.ForfaitPropre, TypesConstruction.Forfait(p.TypeConstruction), p.Statut,
            p.Activite, libelleActivite, prestation, chantierCommence);
}
