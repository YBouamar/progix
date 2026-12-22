using Progix.SharedKernel;
namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Charge des collaborateurs proposés à une affectation (décidé le 2026-12-14) : dossiers en cours et délai moyen de livraison.
/// Le délai va de la date de lancement de l'affectation (planification) à la remise, sur les remises des 6 derniers mois.
/// « En cours » : affecté et pas encore remis (un travail terminé mais pas encore remis reste en cours).
/// Sans remise sur la période, pas de délai : l'écran affiche « pas assez d'historique ».
/// </summary>
public static class ChargeCollaborateurs
{
    public const string IngenieurDevis = Fonctions.IngenieurDevis;
    public const string Ingenieur = Fonctions.Ingenieur;
    /// <summary>Ingénieur de l'étude d'une dalle (affectation à l'étude, distincte des deux rôles du projet).</summary>
    public const string Etude = "etude";
    public const string Dessinateur = "dessinateur";
    public const string Technicien = Fonctions.Technicien;
    public const string ChefChantier = Fonctions.ChefChantier;

    /// <summary>Types de collaborateur et événement de remise retenu pour chacun.</summary>
    public static readonly IReadOnlyDictionary<string, string> Remises = new Dictionary<string, string>
    {
        [IngenieurDevis] = "devis du projet remis au client (envoyé, ou validé sans envoi)",
        [Ingenieur] = "pré-exécution du projet validée (projets de post-tension)",
        [Etude] = "étude de la dalle déclarée terminée",
        [Dessinateur] = "étape « Plans d'exécution » de la dalle validée",
        [Technicien] = "intervention terminée : toutes les étapes actives de la zone faites (projets de service)",
        [ChefChantier] = "projet remis : dernière dalle à l'étape 11 en post-tension, toutes les zones terminées pour une autre activité",
    };

    /// <summary>Période de remise retenue : 6 mois.</summary>
    public const int MoisHistorique = 6;

    /// <summary>
    /// Affectation d'une personne à une cible (projet ou dalle selon le type), du début à la fin (null : toujours affectée).
    /// <paramref name="Lancement"/> : date de lancement du travail, point de départ du délai (décidé le 2026-12-14).
    /// </summary>
    public sealed record Periode(Guid UserId, Guid CibleId, DateOnly Debut, DateOnly? Fin, DateOnly Lancement);

    /// <summary>
    /// Ce qui se remet : un projet ou une dalle, rattaché à la cible des affectations. <paramref name="Remises"/> : dates de remise connues ;
    /// <paramref name="Livre"/> : vrai si le livrable est remis à ce jour (il ne compte plus en cours).
    /// </summary>
    public sealed record Livrable(Guid CibleId, IReadOnlyList<DateOnly> Remises, bool Livre);

    public sealed record Charge(Guid UserId, string Nom, int EnCours, int Remises, double? DelaiMoyen);

    /// <summary>
    /// Calcule la charge de chaque candidat. Pour chaque affectation et chaque livrable de sa cible :
    /// la première remise comprise entre le début et la fin de l'affectation compte pour la personne si elle date de moins de 6 mois,
    /// avec un délai en jours égal à la remise moins la date de lancement ; un livrable pas encore remis compte en cours si l'affectation est active.
    /// </summary>
    public static IReadOnlyList<Charge> Calculer(IEnumerable<(Guid Id, string Nom)> candidats, IReadOnlyList<Periode> periodes,
        IReadOnlyList<Livrable> livrables, DateOnly aujourdhui)
    {
        var depuis = aujourdhui.AddMonths(-MoisHistorique);
        var parCible = livrables.ToLookup(l => l.CibleId);
        var parPersonne = periodes.ToLookup(p => p.UserId);
        return candidats.Select(c =>
        {
            int enCours = 0;
            var delais = new List<int>();
            foreach (var p in parPersonne[c.Id])
                foreach (var l in parCible[p.CibleId])
                {
                    var remise = l.Remises.Where(r => r >= p.Debut && (p.Fin is null || r <= p.Fin)).Order().Cast<DateOnly?>().FirstOrDefault();
                    if (remise is { } r) { if (r >= depuis && r <= aujourdhui) delais.Add(r.DayNumber - p.Lancement.DayNumber); }
                    else if (p.Fin is null && !l.Livre) enCours++;
                }
            return new Charge(c.Id, c.Nom, enCours, delais.Count, delais.Count == 0 ? null : Math.Round(delais.Average(), 1));
        }).ToList();
    }

    /// <summary>Du moins chargé au plus chargé : moins de dossiers en cours, puis délai le plus court (sans historique en dernier), puis le nom.</summary>
    public static IReadOnlyList<Charge> Trier(IEnumerable<Charge> charges) =>
        charges.OrderBy(c => c.EnCours).ThenBy(c => c.DelaiMoyen is null).ThenBy(c => c.DelaiMoyen).ThenBy(c => c.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// Remise d'une zone de service : la date de la dernière étape faite, une fois toutes les étapes actives faites ; null sinon
    /// (ou si l'activité n'a aucune étape active).
    /// </summary>
    public static DateOnly? RemiseZone(IReadOnlyCollection<Guid> etapesActives, IReadOnlyDictionary<Guid, DateTime> faites) =>
        etapesActives.Count > 0 && etapesActives.All(faites.ContainsKey)
            ? HeureMaroc.Jour(etapesActives.Max(e => faites[e])) : null;

    /// <summary>
    /// Remise d'un projet suivi par un chef de chantier (décidé le 2026-12-14) : la date de la dernière remise de ses dalles ou zones,
    /// une fois toutes remises (dernière dalle à l'étape 11 en post-tension, toutes les zones terminées ailleurs) ; null sinon, ou sans dalle ni zone.
    /// </summary>
    public static DateOnly? RemiseProjet(IReadOnlyCollection<DateOnly?> remises) =>
        remises.Count > 0 && remises.All(r => r is not null) ? remises.Max() : null;
}
