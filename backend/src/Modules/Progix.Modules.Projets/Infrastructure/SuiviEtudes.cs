using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Une dalle dans l'étude de son projet.</summary>
/// <param name="Detail">Ce qui reste à faire à cette étape, ou null.</param>
/// <param name="Depassement">Plus chère que le devis, sans accord : signalé sans montant.</param>
public sealed record DalleEnEtude(Dalle Dalle, string Etape, string? Detail, bool Depassement);

/// <summary>Un projet et l'avancement de son étude, calculés à la lecture.</summary>
public sealed record ProjetEnEtude(Projet Projet, Affectation? Ingenieur, IReadOnlyList<DalleEnEtude> Dalles, EtudeDevis Devis)
{
    public IReadOnlyCollection<string> Etapes { get; } = Dalles.Select(d => d.Etape).ToList();
    public string Etape => EtapesEtude.DuProjet(Etapes);
    public int Terminees => Dalles.Count(d => d.Etape == EtapesEtude.Terminee);
    public string Situation(DateOnly jour) => DateEtude.Situation(Projet.DateEtude, Projet.DateEtudePhase, Projet.DateEtudeFixeeLe, Etapes, Devis.ValideLe, jour);
}

/// <summary>Étude des projets (2026-12-26) : la page Étude, la fiche du projet, la cloche et le chiffre du menu lisent tous ici. Toujours en lot, jamais une requête par projet.</summary>
public class SuiviEtudes(ProjetsDbContext db, IEtudesDevis devis)
{
    /// <summary>Projets encore en étude : ni supprimés ni terminés, sans dalle ou avec une dalle dont l'étude n'est pas terminée (même règle qu'<see cref="EtapesEtude.Pour"/>).</summary>
    public static IQueryable<Projet> EnEtude(ProjetsDbContext db) => db.Projets.AsNoTracking().Where(p => !p.Supprime && p.Statut != StatutsProjet.Termine
        && (!db.Dalles.Any(d => d.ProjetId == p.Id)
            || db.Dalles.Any(d => d.ProjetId == p.Id && d.FichiersValidesLe == null && d.EtapesFaites < 1 && !db.VersionsPlans.Any(v => v.DalleId == d.Id))));

    /// <summary>Projets dont la personne est l'ingénieur d'étude.</summary>
    public static IQueryable<Guid> DeLIngenieur(ProjetsDbContext db, Guid userId) =>
        db.Affectations.Where(a => a.Fonction == Fonctions.IngenieurEtude && a.Fin == null && a.UserId == userId).Select(a => a.ProjetId);

    public async Task<ProjetEnEtude?> UnAsync(Guid projetId, CancellationToken ct = default) =>
        (await ChargerAsync(db.Projets.AsNoTracking().Where(p => p.Id == projetId), ct)).FirstOrDefault();

    public async Task<List<ProjetEnEtude>> ChargerAsync(IQueryable<Projet> projets, CancellationToken ct = default)
    {
        var liste = await projets.ToListAsync(ct);
        var ids = liste.Select(p => p.Id).ToList();
        var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync(ct);
        var avecDossier = (await db.VersionsPlans.AsNoTracking().Where(v => db.Dalles.Any(d => d.Id == v.DalleId && ids.Contains(d.ProjetId))).Select(v => v.DalleId).Distinct().ToListAsync(ct)).ToHashSet();
        var ingenieurs = await db.Affectations.AsNoTracking().Where(a => ids.Contains(a.ProjetId) && a.Fonction == Fonctions.IngenieurEtude && a.Fin == null).ToDictionaryAsync(a => a.ProjetId, ct);
        var parProjet = dalles.ToLookup(d => d.ProjetId);
        var etats = await devis.EtatsAsync(liste.ToDictionary(p => p.Id, p => (IReadOnlyList<DalleResume>)parProjet[p.Id].Select(d => ProjetsLookup.ResumeDalle(d, p.Code)).ToList()), ct);
        return liste.Select(p =>
        {
            var etat = etats.GetValueOrDefault(p.Id, EtudeDevis.Aucun);
            return new ProjetEnEtude(p, ingenieurs.GetValueOrDefault(p.Id), parProjet[p.Id].Select(d => Suivre(d, avecDossier.Contains(d.Id), etat)).ToList(), etat);
        }).ToList();
    }

    private static DalleEnEtude Suivre(Dalle d, bool aUnDossier, EtudeDevis etat)
    {
        var devis = etat.Dalles.GetValueOrDefault(d.Id);
        var etape = EtapesEtude.Pour(d, aUnDossier, devis, etat.ChiffrageValide);
        var detail = etape switch
        {
            EtapesEtude.ChezClient when devis == DevisDeDalle.Expire => "Devis expiré",
            EtapesEtude.PreExecution => d.AdaptPreExecution is { AvecPt: true, AvecRebar: true } ? "Chiffrage à valider" : "Exports à déposer",
            _ => null,
        };
        return new DalleEnEtude(d, etape, detail, etape is EtapesEtude.PreExecution or EtapesEtude.Fichiers && etat.Depassements.Contains(d.Id));
    }
}
