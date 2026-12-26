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

/// <summary>
/// Avis d'échéance d'une étude (2026-12-26) : la veille, le jour même, puis en retard dès le lendemain. Trois avis distincts, chacun sa notification.
/// </summary>
public static class EcheanceEtude
{
    public const string Veille = "veille";
    public const string Jour = "jour";
    public const string Retard = "retard";

    /// <summary>L'avis du jour et l'instant où il a commencé (minuit au Maroc), ou null tant que la date est plus lointaine.</summary>
    public static (string Genre, DateTime Debut)? Pour(DateOnly livraison, DateOnly aujourdhui) =>
        livraison < aujourdhui ? (Retard, HeureMaroc.DebutUtc(livraison.AddDays(1)))
        : livraison == aujourdhui ? (Jour, HeureMaroc.DebutUtc(livraison))
        : livraison == aujourdhui.AddDays(1) ? (Veille, HeureMaroc.DebutUtc(aujourdhui))
        : null;

    /// <summary>L'ingénieur d'étude reçoit les trois ; le directeur, le chef de projet et l'ingénieur en chef, le retard.</summary>
    /// <param name="ingenieurActif">Un ingénieur d'étude en activité est affecté ; sinon la veille et le jour même vont à ceux qui affectent.</param>
    public static bool Destinataire(string genre, bool ingenieur, bool ingenieurActif, bool affecte, bool voitTout) =>
        ingenieur || (genre == Retard ? voitTout : affecte && !ingenieurActif);
}

/// <param name="Date">Jour de livraison, pour un groupe de ce jour.</param>
/// <param name="Nb">Vrai nombre de projets du groupe, même coupé par la page ou par l'aperçu.</param>
public sealed record GroupeEtudes(string Code, DateOnly? Date, int Nb, int Montres);
/// <param name="Dates">Nombre de projets rangés à un jour : eux seuls se paginent.</param>
public sealed record PageEtudes<T>(IReadOnlyList<T> Items, IReadOnlyList<GroupeEtudes> Groupes, int Page, int Dates);

/// <summary>
/// Rangement de la page Étude, comme le Planning (2026-12-26) : à planifier, puis jour par jour, puis chez le client, dont les dates suspendues ne se rangent pas à un jour.
/// </summary>
public static class RangementEtudes
{
    public const string APlanifier = "a_planifier";
    public const string Jour = "jour";
    public const string Client = "client";

    /// <summary>Projets montrés d'office dans un groupe sans jour, pour qu'il ne repousse pas les jours.</summary>
    public const int Apercu = 10;

    public static string Groupe(string situation) => situation switch { DateEtude.Attente => Client, DateEtude.SansDate or DateEtude.Nouvelle => APlanifier, _ => Jour };

    /// <summary>Filtre par date de livraison, les mêmes choix que dans le Planning. Une date suspendue n'est à aucun jour, et n'est pas « sans date ».</summary>
    public static bool Retient(string? quand, DateOnly? du, DateOnly? au, string groupe, DateOnly? date, DateOnly aujourdhui)
    {
        var jour = groupe == Jour ? date : null;
        var lundi = aujourdhui.AddDays(-(((int)aujourdhui.DayOfWeek + 6) % 7));
        return quand switch
        {
            "retard" => jour < aujourdhui,
            "aujourdhui" => jour == aujourdhui,
            "semaine" => jour >= lundi && jour <= lundi.AddDays(6),
            "sans_date" => groupe == APlanifier,
            _ => true,
        } && (du is null || jour >= du) && (au is null || jour <= au);
    }

    /// <summary>« À planifier » en tête de la première page, les jours de la page, puis « Chez le client ».</summary>
    public static PageEtudes<T> Decouper<T>(IReadOnlyList<T> aPlanifier, IReadOnlyList<(T Element, DateOnly Date)> dates, IReadOnlyList<T> client, int page, int taille, bool toutAPlanifier, bool toutClient)
    {
        var n = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(dates.Count / (double)taille)));
        var items = new List<T>();
        var groupes = new List<GroupeEtudes>();
        void SansJour(string code, IReadOnlyList<T> liste, bool tout)
        {
            if (liste.Count == 0) return;
            var montres = tout ? liste : liste.Take(Apercu).ToList();
            items.AddRange(montres);
            groupes.Add(new(code, null, liste.Count, montres.Count));
        }

        if (n == 1) SansJour(APlanifier, aPlanifier, toutAPlanifier);
        var totaux = dates.GroupBy(x => x.Date).ToDictionary(g => g.Key, g => g.Count());
        foreach (var jour in dates.Skip((n - 1) * taille).Take(taille).GroupBy(x => x.Date).OrderBy(g => g.Key))
        {
            items.AddRange(jour.Select(x => x.Element));
            groupes.Add(new(Jour, jour.Key, totaux[jour.Key], jour.Count()));
        }
        SansJour(Client, client, toutClient);
        return new(items, groupes, n, dates.Count);
    }
}
