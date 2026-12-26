using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Étude d'un projet (décidée le 2026-12-26) : du devis à la validation des fichiers de ses dalles. Le projet porte un seul ingénieur d'étude
/// (voir <see cref="Affectation"/>, <see cref="Fonctions.IngenieurEtude"/>) et une date de livraison ; l'avancement se calcule, il ne se déclare pas.
/// </summary>
public static class EtudeProjet
{
    /// <summary>Fonctions qui voient le menu Étude ; un ingénieur n'y voit que ses projets.</summary>
    public static readonly string[] RolesVue = [.. Policies.RolesAffectationEtude, Roles.Ingenieur];

    /// <summary>Fonctions que l'on peut affecter à une étude, ou à une demande du planning.</summary>
    public static readonly string[] RolesIngenieur = [Roles.Ingenieur, Roles.IngenieurChef];

    /// <summary>Auteur des affectations reprises à la mise en service : elles ne préviennent personne.</summary>
    public const string Reprise = "Reprise";
}

/// <summary>Où en est une dalle dans l'étude, dans l'ordre du travail. L'étape d'un projet est la moins avancée de ses dalles non terminées.</summary>
public static class EtapesEtude
{
    /// <summary>Projet sans dalle.</summary>
    public const string DallesASaisir = "dalles_a_saisir";
    public const string DevisAFaire = "devis_a_faire";
    public const string DevisEnCours = "devis_en_cours";
    public const string ChezClient = "chez_client";
    public const string PreExecution = "pre_execution";
    public const string Fichiers = "fichiers";
    public const string Terminee = "terminee";

    public static readonly string[] Ordre = [DallesASaisir, DevisAFaire, DevisEnCours, ChezClient, PreExecution, Fichiers, Terminee];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [DallesASaisir] = "Dalles à saisir", [DevisAFaire] = "Devis à faire", [DevisEnCours] = "Devis en cours", [ChezClient] = "Chez le client",
        [PreExecution] = "Pré-exécution", [Fichiers] = "Fichiers à valider", [Terminee] = "Terminée",
    };

    /// <param name="chiffrageValide">Pré-exécution du projet validée : ses exports et son chiffrage sont faits.</param>
    public static string Pour(Dalle d, bool aUnDossier, DevisDeDalle devis, bool chiffrageValide) =>
        d.FichiersValidesLe is not null || DalleRetenue.Engagee(d, aUnDossier) ? Terminee
        : devis switch
        {
            DevisDeDalle.Aucun => DevisAFaire,
            DevisDeDalle.EnCours => DevisEnCours,
            DevisDeDalle.Envoye or DevisDeDalle.Expire => ChezClient,
            _ => chiffrageValide ? Fichiers : PreExecution,
        };

    /// <summary>Barre de quatre crans : devis fait, devis accepté, pré-exécution, fichiers validés.</summary>
    public static int Crans(string etape) => etape switch { ChezClient => 1, PreExecution => 2, Fichiers => 3, Terminee => 4, _ => 0 };

    public static string DuProjet(IReadOnlyCollection<string> dalles) => dalles.Count == 0 ? DallesASaisir : dalles.MinBy(Rang)!;

    public static int Rang(string etape) => Array.IndexOf(Ordre, etape);
}

/// <summary>
/// Date de livraison de l'étude. Elle retient l'étape pour laquelle elle a été fixée : à l'acceptation du devis, une date fixée pour le devis ne vaut plus,
/// une date fixée pendant l'attente du client vaut pour la suite.
/// </summary>
public static class DateEtude
{
    public const string PourLeDevis = "devis";
    public const string PourLaSuite = "suite";

    public const string SansDate = "sans_date";
    /// <summary>Devis accepté depuis que la date a été fixée : il en faut une nouvelle.</summary>
    public const string Nouvelle = "nouvelle_date";
    /// <summary>Tout attend le client : la date est suspendue.</summary>
    public const string Attente = "attente_client";
    public const string Retard = "retard";
    public const string Proche = "proche";
    public const string AVenir = "a_venir";
    public const string Terminee = "terminee";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [SansDate] = "Sans date", [Nouvelle] = "Nouvelle date à fixer", [Attente] = "En attente du client", [Retard] = "En retard", [Proche] = "Dans les 24 h",
        [AVenir] = "À venir", [Terminee] = "Étude terminée",
    };

    /// <summary>Étape à retenir avec une date fixée maintenant.</summary>
    /// <param name="etapes">Étapes de toutes les dalles du projet.</param>
    public static string Phase(IReadOnlyCollection<string> etapes) =>
        etapes.Count == 0 || etapes.Any(e => e is EtapesEtude.DevisAFaire or EtapesEtude.DevisEnCours) ? PourLeDevis : PourLaSuite;

    /// <summary>Date fixée pour un devis que le client a accepté ensuite.</summary>
    public static bool Perimee(DateOnly? date, string? phase, DateTime? fixeeLe, DateTime? devisValideLe) =>
        date is not null && phase == PourLeDevis && devisValideLe > fixeeLe;

    public static string Situation(DateOnly? date, string? phase, DateTime? fixeeLe, IReadOnlyCollection<string> etapes, DateTime? devisValideLe, DateOnly aujourdhui)
    {
        var ouvertes = etapes.Where(e => e != EtapesEtude.Terminee).ToList();
        if (etapes.Count > 0 && ouvertes.Count == 0) return Terminee;
        if (ouvertes.Count > 0 && ouvertes.All(e => e == EtapesEtude.ChezClient)) return Attente;
        if (Perimee(date, phase, fixeeLe, devisValideLe)) return Nouvelle;
        return date is not { } d ? SansDate : d < aujourdhui ? Retard : d <= aujourdhui.AddDays(1) ? Proche : AVenir;
    }
}
