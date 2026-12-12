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
