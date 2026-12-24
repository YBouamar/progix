using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Avis de l'ingénieur d'exécution sur les plans d'une dalle avant le bureau de contrôle (2026-12-24) : bons pour envoi, ou renvoyés avec un motif.
/// Il porte sur une version et sur ses fichiers exacts : un fichier changé, une MODIF ou une réponse du bureau demandent un nouvel avis. Rien ne s'efface.
/// </summary>
public class ControlePlans : Entity
{
    public const int MotifMax = 1000;

    public Guid DalleId { get; set; }
    public Guid VersionId { get; set; }
    public char Lettre { get; set; }
    public bool Bons { get; set; }
    public string? Motif { get; set; }
    public string Par { get; set; } = "";
    /// <summary>Empreinte des fichiers de plans au moment de l'avis.</summary>
    public string Fichiers { get; set; } = "";
}

/// <summary>Où en sont les plans d'une dalle avec l'ingénieur d'exécution, testable sans base.</summary>
public static class SituationPlans
{
    public const string EnPreparation = "en_preparation";
    public const string AValider = "a_valider";
    public const string Bons = "bons";
    public const string Renvoyes = "renvoyes";
    /// <summary>Non validés par le bureau de contrôle : à reprendre dans une modification.</summary>
    public const string RefusesBct = "refuses_bct";
    /// <summary>Partis au bureau de contrôle, ou validés par lui.</summary>
    public const string Partis = "partis";

    /// <param name="Manque">Ce qui empêche encore l'ingénieur de valider.</param>
    /// <param name="Change">Plans déjà validés, changés ou revenus du bureau de contrôle depuis.</param>
    public record Situation(string Code, string Label, string? Manque = null, bool Change = false, ControlePlans? Dernier = null);

    /// <param name="v">Dernière version des plans.</param>
    /// <param name="controles">Avis donnés sur la dalle.</param>
    public static Situation Pour(int etapesFaites, VersionPlan? v, EmpreinteFichiers? fichiers, int dessinateurs, decimal surface, IEnumerable<ControlePlans> controles, IReadOnlyCollection<EnvoiBct> envois)
    {
        if (etapesFaites >= Etapes.ValidationBct || envois.Any(e => e.EnAttente)) return new(Partis, "Plans envoyés");
        if (v is null) return new(EnPreparation, "Plans en préparation", "Aucune version des plans n'est ouverte.");
        var dernier = controles.Where(c => c.VersionId == v.Id).MaxBy(c => c.CreatedAt);
        var reponse = envois.Where(e => e.AnnuleLe is null && e.Lettre == v.Lettre && e.ReponseSaisieLe is not null).MaxBy(e => e.Numero);
        var vaut = dernier is not null && dernier.Fichiers == (fichiers?.Cle ?? "") && !(reponse?.ReponseSaisieLe > dernier.CreatedAt);
        if (vaut && dernier!.Bons) return new(Bons, "Bons pour envoi", Dernier: dernier);
        if (vaut) return new(Renvoyes, "Plans renvoyés", Dernier: dernier);
        if (Manque(v, fichiers, dessinateurs, surface) is { } manque) return new(EnPreparation, "Plans en préparation", manque, dernier?.Bons == true, dernier);
        if (reponse?.Reponse == EnvoiBct.NonValide) return new(RefusesBct, "À reprendre", Change: true, Dernier: dernier);
        return new(AValider, "À valider par l'ingénieur", Change: dernier?.Bons == true, Dernier: dernier);
    }

    /// <summary>Plans prêts : plan et modèle déposés, dossier terminé ou prêt à l'être.</summary>
    private static string? Manque(VersionPlan v, EmpreinteFichiers? fichiers, int dessinateurs, decimal surface)
    {
        var l = new List<string>();
        if (fichiers?.Categories.Contains(VersionPlan.Plan) != true) l.Add("le plan d'exécution");
        if (fichiers?.Categories.Contains(VersionPlan.Modele) != true) l.Add("le modèle de calcul");
        if (l.Count > 0) return $"Il manque {string.Join(" et ", l)} dans la version {v.Lettre}.";
        return v.Etat == ExecutionDalle.Termine ? null : ExecutionDalle.RefusTerminer(v.Etat, true, dessinateurs, surface, null);
    }

    /// <summary>Refus de l'envoi au bureau de contrôle tant que les plans ne sont pas déclarés bons, ou null.</summary>
    public static string? RefusEnvoi(Situation s, char lettre, bool ingenieur) => s.Code switch
    {
        Bons => null,
        Renvoyes => $"l'ingénieur d'exécution a renvoyé les plans {lettre} : {s.Dernier!.Motif}",
        _ => $"l'ingénieur d'exécution n'a pas déclaré les plans {lettre} bons pour envoi{(s.Change ? ", ils ont changé ou sont revenus du bureau de contrôle depuis sa validation" : "")}"
             + (ingenieur ? "" : " (aucun ingénieur d'exécution n'est affecté au projet : affectez-le en tête de l'onglet Exécution)"),
    };

    public static string? RefusValider(Situation s) => s.Code switch
    {
        AValider or Renvoyes or RefusesBct => null,
        Bons => "ces plans sont déjà déclarés bons pour envoi",
        Partis => "ces plans sont déjà partis au bureau de contrôle",
        _ => s.Manque ?? "ces plans ne sont pas prêts",
    };

    public static string? RefusRenvoyer(Situation s, string? motif) =>
        s.Code == Partis ? "Ces plans sont déjà partis au bureau de contrôle."
        : s.Code == Renvoyes ? "Ces plans sont déjà renvoyés."
        : s.Code == EnPreparation ? s.Manque
        : string.IsNullOrWhiteSpace(motif) ? "Indiquez pourquoi les plans sont renvoyés."
        : motif.Trim().Length > ControlePlans.MotifMax ? $"Le motif ne dépasse pas {ControlePlans.MotifMax} caractères."
        : null;
}
