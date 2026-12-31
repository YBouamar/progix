using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Avis donné sur les plans d'une dalle avant le bureau de contrôle, en deux temps : l'approbation du dessinateur en chef (2026-12-31), puis l'accord
/// de l'ingénieur d'exécution (2026-12-24). Bons, ou renvoyés avec un motif. Il porte sur une version et sur ses fichiers exacts : un fichier changé,
/// une MODIF ou une réponse du bureau demandent de nouveaux avis. Rien ne s'efface.
/// </summary>
public class ControlePlans : Entity
{
    public const int MotifMax = 1000;
    /// <summary>Approbation du dessinateur en chef, la première.</summary>
    public const string Dessin = "dessin";
    /// <summary>Accord de l'ingénieur d'exécution, « bons pour envoi ».</summary>
    public const string Ingenieur = "ingenieur";

    public Guid DalleId { get; set; }
    public Guid VersionId { get; set; }
    public char Lettre { get; set; }
    public string Niveau { get; set; } = Ingenieur;
    public bool Bons { get; set; }
    public string? Motif { get; set; }
    public string Par { get; set; } = "";
    /// <summary>Empreinte des fichiers de plans au moment de l'avis.</summary>
    public string Fichiers { get; set; } = "";
}

/// <summary>Où en sont les plans d'une dalle avant le bureau de contrôle, testable sans base.</summary>
public static class SituationPlans
{
    public const string EnPreparation = "en_preparation";
    /// <summary>Prêts : le dessinateur en chef les approuve.</summary>
    public const string AApprouver = "a_approuver";
    /// <summary>Approuvés : l'ingénieur d'exécution les déclare bons pour envoi.</summary>
    public const string AValider = "a_valider";
    public const string Bons = "bons";
    public const string Renvoyes = "renvoyes";
    /// <summary>Non validés par le bureau de contrôle : à reprendre dans une modification.</summary>
    public const string RefusesBct = "refuses_bct";
    /// <summary>Partis au bureau de contrôle, ou validés par lui.</summary>
    public const string Partis = "partis";

    /// <param name="Manque">Ce qui empêche encore d'approuver.</param>
    /// <param name="Approbation">Approbation du dessinateur en chef, si elle vaut toujours.</param>
    /// <param name="Change">Plans déjà validés, changés ou revenus du bureau de contrôle depuis.</param>
    public record Situation(string Code, string Label, string? Manque = null, bool Change = false, ControlePlans? Dernier = null, ControlePlans? Approbation = null);

    /// <param name="v">Dernière version des plans.</param>
    /// <param name="controles">Avis donnés sur la dalle.</param>
    public static Situation Pour(int etapesFaites, VersionPlan? v, EmpreinteFichiers? fichiers, int dessinateurs, decimal surface, IEnumerable<ControlePlans> controles, IReadOnlyCollection<EnvoiBct> envois)
    {
        if (etapesFaites >= Etapes.ValidationBct || envois.Any(e => e.EnAttente)) return new(Partis, "Plans envoyés");
        if (v is null) return new(EnPreparation, "Plans en préparation", "Aucune version des plans n'est ouverte.");
        var siens = controles.Where(c => c.VersionId == v.Id).ToList();
        var dernier = siens.MaxBy(c => c.CreatedAt);
        var chef = siens.Where(c => c.Niveau == ControlePlans.Dessin).MaxBy(c => c.CreatedAt);
        var ingenieur = siens.Where(c => c.Niveau == ControlePlans.Ingenieur).MaxBy(c => c.CreatedAt);
        var reponse = envois.Where(e => e.AnnuleLe is null && e.Lettre == v.Lettre && e.ReponseSaisieLe is not null).MaxBy(e => e.Numero);
        bool Vaut(ControlePlans? c) => c is not null && c.Fichiers == (fichiers?.Cle ?? "") && !(reponse?.ReponseSaisieLe > c.CreatedAt);
        var approbation = Vaut(chef) && chef!.Bons ? chef : null;
        // L'ingénieur se prononce après le dessinateur en chef : un accord plus ancien que l'approbation ne vaut plus.
        if (approbation is not null && Vaut(ingenieur) && ingenieur!.CreatedAt > approbation.CreatedAt)
            return ingenieur.Bons ? new(Bons, "Bons pour envoi", Dernier: ingenieur, Approbation: approbation) : new(Renvoyes, "Plans renvoyés", Dernier: ingenieur, Approbation: approbation);
        if (Vaut(chef) && !chef!.Bons) return new(Renvoyes, "Plans renvoyés", Dernier: chef);
        if (Manque(v, fichiers, dessinateurs, surface) is { } manque) return new(EnPreparation, "Plans en préparation", manque, dernier?.Bons == true, dernier, approbation);
        if (approbation is not null) return new(AValider, "À valider par l'ingénieur", Change: ingenieur?.Bons == true, Dernier: dernier, Approbation: approbation);
        if (reponse?.Reponse == EnvoiBct.NonValide) return new(RefusesBct, "À reprendre", Change: true, Dernier: dernier);
        return new(AApprouver, "À approuver par le dessinateur en chef", Change: chef?.Bons == true, Dernier: dernier);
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

    private const string Changes = ", ils ont changé ou sont revenus du bureau de contrôle depuis";

    /// <summary>Refus de l'envoi au bureau de contrôle sans l'approbation du dessinateur en chef puis l'accord de l'ingénieur, ou null.</summary>
    public static string? RefusEnvoi(Situation s, char lettre, bool ingenieur) => s.Code switch
    {
        Bons => null,
        Renvoyes => $"{(s.Dernier!.Niveau == ControlePlans.Dessin ? "le dessinateur en chef" : "l'ingénieur d'exécution")} a renvoyé les plans {lettre} : {s.Dernier.Motif}",
        _ when s.Approbation is null => $"les plans {lettre} ne sont pas approuvés par le dessinateur en chef{(s.Change ? Changes + " son approbation" : "")}",
        _ => $"l'ingénieur d'exécution n'a pas déclaré les plans {lettre} bons pour envoi{(s.Change ? Changes + " sa validation" : "")}"
             + (ingenieur ? "" : " (aucun ingénieur d'exécution n'est affecté au projet : affectez-le en tête de l'onglet Exécution)"),
    };

    public static string? RefusApprouver(Situation s) => s.Code switch
    {
        AApprouver or RefusesBct => null,
        Renvoyes when s.Dernier!.Niveau == ControlePlans.Dessin => null,
        AValider or Bons or Renvoyes => "ces plans sont déjà approuvés par le dessinateur en chef",
        Partis => "ces plans sont déjà partis au bureau de contrôle",
        _ => s.Manque ?? "ces plans ne sont pas prêts",
    };

    public static string? RefusValider(Situation s) => s.Code switch
    {
        AValider => null,
        Renvoyes when s.Dernier!.Niveau == ControlePlans.Ingenieur => null,
        AApprouver or Renvoyes or RefusesBct => "ces plans doivent d'abord être approuvés par le dessinateur en chef",
        Bons => "ces plans sont déjà déclarés bons pour envoi",
        Partis => "ces plans sont déjà partis au bureau de contrôle",
        _ => s.Manque ?? "ces plans ne sont pas prêts",
    };

    /// <summary>Niveau auquel la personne renvoie les plans, ou null si ce n'est pas à elle : avant l'approbation, l'ingénieur attend son tour.</summary>
    public static string? NiveauRenvoi(Situation s, bool approuve, bool valide) =>
        s.Approbation is not null && valide ? ControlePlans.Ingenieur : approuve ? ControlePlans.Dessin : null;

    public static string? RefusRenvoyer(Situation s, string? motif) =>
        s.Code == Partis ? "Ces plans sont déjà partis au bureau de contrôle."
        : s.Code == Renvoyes ? "Ces plans sont déjà renvoyés."
        : s.Code == EnPreparation ? s.Manque
        : string.IsNullOrWhiteSpace(motif) ? "Indiquez pourquoi les plans sont renvoyés."
        : motif.Trim().Length > ControlePlans.MotifMax ? $"Le motif ne dépasse pas {ControlePlans.MotifMax} caractères."
        : null;
}
