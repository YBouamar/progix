using System.Globalization;
using System.Text;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Nature d'une étape d'activité : elle dit comment l'étape se réalise.</summary>
public static class NaturesEtape
{
    public const string Simple = "simple", Fabrication = "fabrication", Livraison = "livraison", Pose = "pose";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Simple] = "Simple : faite par un clic",
        [Fabrication] = "Fabrication : faite quand des lots de production couvrent la zone",
        [Livraison] = "Livraison : ouvre la zone au bon de livraison",
        [Pose] = "Pose : par le chef de chantier choisi, close par un procès-verbal de fin de pose",
    };

    /// <summary>Natures qui ne peuvent figurer qu'une fois dans une activité.</summary>
    public static readonly string[] Uniques = [Fabrication, Livraison, Pose];
}

/// <summary>
/// Activité d'un projet (lot 4 BECOMAR), réglable dans « Activités et étapes ». La post-tension garde son suivi en 11 étapes codé :
/// elle figure dans la liste sans étapes réglables et ne se modifie pas.
/// </summary>
public class Activite : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
    public List<EtapeActivite> Etapes { get; set; } = [];

    /// <summary>
    /// Prestation de service (lot 5 : renforcement, réparation, inspection) : l'étape de nature « livraison » donne un bon d'intervention,
    /// et l'ingénieur en charge du projet pilote l'opération : il réalise toutes les étapes, sans répartition par fonction (décidé le 2026-12-12).
    /// </summary>
    public bool Prestation { get; set; }

    /// <summary>Articles produits à l'usine pour cette activité : seuls leurs lots se rattachent aux zones (étape de fabrication).</summary>
    public List<Guid> ArticleIds { get; set; } = [];
}

/// <summary>Étape d'une activité : nom, ordre, nature, fonctions qui la réalisent, document exigé.</summary>
public class EtapeActivite : Entity
{
    public Guid ActiviteId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    public string Nature { get; set; } = NaturesEtape.Simple;

    /// <summary>Codes des fonctions qui réalisent l'étape ; le chef de projet et le directeur le peuvent toujours.</summary>
    public List<string> Fonctions { get; set; } = [];

    /// <summary>Document à déposer sur la zone avant de marquer l'étape faite (libellé), ou rien.</summary>
    public string? DocumentExige { get; set; }
    public bool Actif { get; set; } = true;
}

public static class Activites
{
    public const string PostTension = "post_tension";

    /// <summary>Activités de départ (décidé le 2026-12-11) et leurs étapes de départ, les mêmes pour les trois (décidé le 2026-12-12).</summary>
    public static readonly (string Code, string Libelle)[] Depart =
        [(PostTension, "Post-tension"), ("dalles_alveolees", "Dalles alvéolées"), ("plancher_reticule", "Plancher réticulé"), ("charpente_beton", "Charpente béton")];

    public static readonly (string Libelle, string Nature, string[] Fonctions, string? Document)[] EtapesDepart =
    [
        ("Étude", NaturesEtape.Simple, [Roles.IngenieurChef, Roles.Ingenieur], null),
        ("Validation par le bureau de contrôle", NaturesEtape.Simple, [Roles.IngenieurChef, Roles.Ingenieur, Roles.ResponsableAdministratif], "Avis du bureau de contrôle"),
        ("Plans d'exécution", NaturesEtape.Simple, [Roles.DessinateurChef, Roles.Dessinateur], "Plans d'exécution"),
        ("Fabrication", NaturesEtape.Fabrication, [Roles.ResponsableProduction], null),
        ("Livraison", NaturesEtape.Livraison, [Roles.ResponsableLogistique, Roles.ResponsableAdministratif], null),
        ("Pose", NaturesEtape.Pose, [Roles.ChefChantier, Roles.ResponsableChantier, Roles.ChefRegion], "Procès-verbal de fin de pose"),
    ];

    /// <summary>Motif de refus des étapes d'une activité (hors post-tension), ou null.</summary>
    public static string? RefusEtapes(string activite, IReadOnlyList<(string Libelle, string Nature, bool Actif)> etapes)
    {
        if (etapes.Count(e => e.Actif) == 0) return $"L'activité « {activite} » doit garder au moins une étape active.";
        if (etapes.Any(e => string.IsNullOrWhiteSpace(e.Libelle))) return $"Chaque étape de « {activite} » a un nom.";
        if (etapes.Any(e => !NaturesEtape.Labels.ContainsKey(e.Nature))) return "Nature d'étape inconnue.";
        if (etapes.GroupBy(e => e.Libelle.Trim().ToUpperInvariant()).FirstOrDefault(g => g.Count() > 1) is { } d)
            return $"L'étape « {d.First().Libelle.Trim()} » figure deux fois dans « {activite} ».";
        foreach (var n in NaturesEtape.Uniques)
            if (etapes.Count(e => e.Nature == n) > 1) return $"« {activite} » a plusieurs étapes de nature « {n} » : une seule est permise.";
        // La pose suit la livraison, qui suit la fabrication, quand ces étapes existent.
        int Rang(string n) => etapes.Select((e, i) => (e, i)).Where(x => x.e.Nature == n).Select(x => x.i).DefaultIfEmpty(-1).First();
        var (f, l, p) = (Rang(NaturesEtape.Fabrication), Rang(NaturesEtape.Livraison), Rang(NaturesEtape.Pose));
        if (f >= 0 && l >= 0 && l < f) return $"Dans « {activite} », la livraison vient après la fabrication.";
        if (l >= 0 && p >= 0 && p < l) return $"Dans « {activite} », la pose vient après la livraison.";
        return null;
    }

    /// <summary>Code stable tiré du libellé : « Dalles alvéolées » donne « dalles_alveolees ».</summary>
    public static string Code(string libelle, ISet<string> pris)
    {
        var sb = new StringBuilder();
        foreach (var c in libelle.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
        }
        var racine = string.Join('_', sb.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (racine.Length == 0) racine = "activite";
        if (racine.Length > 36) racine = racine[..36];
        var code = racine;
        for (var i = 2; pris.Contains(code); i++) code = $"{racine}_{i}";
        pris.Add(code);
        return code;
    }
}

/// <summary>
/// Avancement d'une zone (dalle) d'un projet hors post-tension dans une étape de son activité. La ligne existe dès que la zone voit l'étape :
/// elle porte les fichiers du document exigé (contexte « etape_zone ») avant même que l'étape soit faite.
/// </summary>
public class EtapeZone : Entity
{
    public Guid DalleId { get; set; }
    public Guid EtapeActiviteId { get; set; }
    public string? FaitPar { get; set; }
    public DateTime? FaitLe { get; set; }
    public string? Remarque { get; set; }
    public bool Fait => FaitLe is not null;

    // Étape forcée (décidé le 2026-12-17) : faite sans ses préalables (document, lots, bon), avec un motif tracé.
    public DateTime? ForceeLe { get; set; }
    public string? ForceePar { get; set; }
    public string? MotifForcage { get; set; }
    public bool Forcee => ForceeLe is not null;
}

/// <summary>Règles du suivi d'une zone dans les étapes de son activité, testables sans base.</summary>
public static class SuiviActivite
{
    /// <summary>Prochaine étape d'une zone : la première étape active, dans l'ordre, qui n'est pas faite ; null quand tout est fait.</summary>
    public static EtapeActivite? Prochaine(IEnumerable<EtapeActivite> etapes, ISet<Guid> faites) =>
        etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).FirstOrDefault(e => !faites.Contains(e.Id));

    /// <summary>
    /// Onglet de la fiche projet où se suit une étape (décidé le 2026-12-22) : Exécution pour les étapes qui précèdent la fabrication, la livraison ou la pose,
    /// Chantier à partir de la première d'entre elles. Un service, piloté de bout en bout par l'ingénieur en charge, reste entièrement dans Exécution.
    /// </summary>
    public static bool DansChantier(bool prestation, IEnumerable<EtapeActivite> etapes, EtapeActivite etape) =>
        !prestation && etapes.Where(e => e.Actif && e.Nature != NaturesEtape.Simple).OrderBy(e => e.Ordre).FirstOrDefault() is { } premiere && etape.Ordre >= premiere.Ordre;

    /// <summary>La fonction de la personne réalise l'étape si l'étape la nomme ; le chef de projet et l'accès complet (directeur) le peuvent toujours.</summary>
    public static bool PeutRealiser(EtapeActivite etape, string? fonction, bool accesComplet) =>
        accesComplet || fonction == Roles.ChefProjet || (fonction is not null && etape.Fonctions.Contains(fonction));

    /// <summary>
    /// Prestation de service (lot 5, décidé le 2026-12-12) : l'ingénieur en charge du projet (ingénieur de réalisation affecté) pilote l'opération et
    /// réalise toutes les étapes, sans répartition par fonction ; le chef de projet et le directeur le peuvent toujours.
    /// </summary>
    public static bool PeutRealiserPrestation(string? fonction, bool accesComplet, bool ingenieurEnCharge) =>
        accesComplet || fonction == Roles.ChefProjet || ingenieurEnCharge;

    /// <summary>Motif de refus de la réalisation d'une étape par une personne, ou null.</summary>
    public static string? Refus(EtapeActivite etape, EtapeActivite? prochaine, bool peut, int documents)
    {
        if (prochaine is null) return "Toutes les étapes de cette zone sont faites.";
        if (prochaine.Id != etape.Id) return $"Les étapes se font dans l'ordre : réalisez d'abord « {prochaine.Libelle} ».";
        if (!peut) return $"Votre fonction ne réalise pas l'étape « {etape.Libelle} ».";
        if (etape.Nature == NaturesEtape.Fabrication) return $"« {etape.Libelle} » se fait en rattachant des lots de production à la zone : elle est faite quand ils couvrent les quantités prévues.";
        if (etape.Nature == NaturesEtape.Livraison) return $"« {etape.Libelle} » se fait en émettant le bon de la zone : bon de livraison (Logistique, Livraisons), ou bon d'intervention pour un service (suivi des zones).";
        if (DocumentExige(etape) is { } doc && documents == 0) return $"Déposez d'abord le document exigé : {doc}.";
        return null;
    }

    public const string ProcesVerbalPose = "Procès-verbal de fin de pose";

    /// <summary>Document à déposer avant de faire l'étape : celui réglé, et toujours un procès-verbal de fin de pose pour la pose (décidé le 2026-12-12).</summary>
    public static string? DocumentExige(EtapeActivite etape) => etape.Nature == NaturesEtape.Pose ? etape.DocumentExige ?? ProcesVerbalPose : etape.DocumentExige;

    /// <summary>
    /// La pose se fait par le chef de chantier choisi (décidé le 2026-12-12) : un chef de chantier ou un chef de région nommé par l'étape doit suivre
    /// le chantier du projet (affectation) ; le responsable des chantiers, le chef de projet et le directeur le peuvent toujours.
    /// </summary>
    public static bool PeutPoser(EtapeActivite etape, string? fonction, bool accesComplet, bool responsableChantiers, bool suitLeChantier) =>
        PeutRealiser(etape, fonction, accesComplet) && (accesComplet || fonction == Roles.ChefProjet || responsableChantiers
            || (fonction is not Roles.ChefChantier and not Roles.ChefRegion) || suitLeChantier);

    /// <summary>Refus de forcer une étape de zone (décidé le 2026-12-17), ou null : seule l'étape en cours se force, avec un motif.</summary>
    public static string? RefusForcage(EtapeActivite etape, EtapeActivite? prochaine, string? motif)
    {
        if (string.IsNullOrWhiteSpace(motif)) return "Le motif est obligatoire pour forcer une étape.";
        if (motif.Trim().Length > ForcageEtape.MotifMax) return $"Le motif ne dépasse pas {ForcageEtape.MotifMax} caractères.";
        if (prochaine is null) return "Toutes les étapes de cette zone sont faites.";
        if (prochaine.Id != etape.Id) return $"Seule l'étape en cours se force : « {prochaine.Libelle} ».";
        return null;
    }

    /// <summary>Étape à défaire : la dernière faite dans l'ordre des étapes actives ; les étapes se défont à rebours.</summary>
    public static EtapeActivite? Derniere(IEnumerable<EtapeActivite> etapes, ISet<Guid> faites) =>
        etapes.Where(e => e.Actif && faites.Contains(e.Id)).OrderBy(e => e.Ordre).LastOrDefault();
}

/// <summary>Quantité prévue d'un article produit pour une zone, dans l'unité de l'article (décidé le 2026-12-12) : elle fixe ce que les lots doivent couvrir.</summary>
public class BesoinZone : Entity
{
    public Guid DalleId { get; set; }
    public Guid ArticleId { get; set; }
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "";
    public decimal Quantite { get; set; }
}

/// <summary>Lot de production rattaché à une zone, avec la quantité prise sur le lot. Il garde le numéro et l'article du lot.</summary>
public class LotZone : Entity
{
    public Guid DalleId { get; set; }
    public Guid LotId { get; set; }
    public string NumeroLot { get; set; } = "";
    public Guid ArticleId { get; set; }
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "";
    public decimal Quantite { get; set; }
    public string Par { get; set; } = "";
}

/// <summary>Règles de la fabrication des zones (lot 4, étape 4), testables sans base.</summary>
public static class FabricationZone
{
    public const string Conforme = "conforme";

    /// <summary>Quantité encore libre d'un lot : sa quantité bonne moins ce qui est déjà rattaché à des zones.</summary>
    public static decimal Disponible(decimal quantiteBonne, decimal dejaRattache) => Math.Max(0, quantiteBonne - dejaRattache);

    /// <summary>Quantité qui reste à couvrir pour un article de la zone.</summary>
    public static decimal Reste(decimal prevu, decimal rattache) => Math.Max(0, prevu - rattache);

    /// <summary>La zone est couverte quand elle a au moins une quantité prévue et que les lots rattachés couvrent chacune.</summary>
    public static bool Couverte(IReadOnlyCollection<BesoinZone> besoins, IReadOnlyCollection<LotZone> lots) =>
        besoins.Count > 0 && besoins.All(b => lots.Where(l => l.ArticleId == b.ArticleId).Sum(l => l.Quantite) >= b.Quantite);

    /// <summary>
    /// Motif de refus d'un rattachement, ou null : seul un lot conforme aux essais se rattache (décidé le 2026-12-12), d'un article de l'activité
    /// prévu pour la zone, sans dépasser ni la quantité libre du lot ni ce qui reste à couvrir.
    /// </summary>
    public static string? RefusRattachement(LotProduction lot, IReadOnlyCollection<Guid> articlesActivite, BesoinZone? besoin, decimal dejaRattacheZone, decimal disponible, decimal quantite)
    {
        if (!articlesActivite.Contains(lot.ArticleId)) return $"« {lot.Designation} » n'est pas un article de cette activité.";
        if (lot.Statut != Conforme)
            return $"Le lot {lot.NumeroLot} n'est pas conforme aux essais du laboratoire ({(lot.Statut == "non_conforme" ? "non conforme" : "sans essai")}) : seul un lot conforme se rattache.";
        if (besoin is null) return $"Indiquez d'abord la quantité prévue de « {lot.Designation} » pour cette zone.";
        if (quantite <= 0) return "La quantité prise sur le lot doit être positive.";
        if (quantite > disponible) return $"Le lot {lot.NumeroLot} n'a plus que {disponible.ToString("0.####", Fr)} {lot.Unite} libres.";
        var reste = Reste(besoin.Quantite, dejaRattacheZone);
        if (reste <= 0) return $"La quantité prévue de « {lot.Designation} » est déjà couverte.";
        if (quantite > reste) return $"Il ne reste que {reste.ToString("0.####", Fr)} {lot.Unite} de « {lot.Designation} » à couvrir pour cette zone.";
        return null;
    }

    /// <summary>Motif de refus d'une quantité prévue, ou null : elle ne descend pas sous ce qui est déjà rattaché.</summary>
    public static string? RefusBesoin(string designation, string unite, decimal quantite, decimal rattache)
    {
        if (quantite < 0) return "La quantité prévue ne peut pas être négative.";
        if (quantite > 10_000_000) return "Quantité prévue trop grande.";
        if (quantite < rattache) return $"Des lots couvrent déjà {rattache.ToString("0.####", Fr)} {unite} de « {designation} » : retirez-en avant de baisser la quantité prévue.";
        return null;
    }

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
}
