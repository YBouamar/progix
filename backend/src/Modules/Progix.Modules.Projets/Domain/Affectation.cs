using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

public static class Fonctions
{
    /// <summary>
    /// Ingénieur de la pré-exécution et de l'exécution du projet (anciennement « ingénieur de réalisation ») : un seul à la fois.
    /// Le code reste « ingenieur » : les affectations d'avant le 2026-12-14 gardent ce rôle, le plus proche (décision du 2026-12-14).
    /// </summary>
    public const string Ingenieur = "ingenieur";
    /// <summary>Ingénieur affecté au devis du projet (décidé le 2026-12-14) : un seul à la fois, distinct de l'ingénieur de pré-exécution et d'exécution.</summary>
    public const string IngenieurDevis = "ingenieur_devis";
    public const string ChefChantier = "chef_chantier";
    /// <summary>Technicien de l'équipe des services (lot 5) : plusieurs par projet.</summary>
    public const string Technicien = "technicien";

    /// <summary>Les deux rôles d'ingénieur du projet : devis, puis pré-exécution et exécution.</summary>
    public static readonly string[] Ingenieurs = [IngenieurDevis, Ingenieur];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [IngenieurDevis] = "Ingénieur du devis",
        [Ingenieur] = "Ingénieur de pré-exécution et d'exécution",
        [ChefChantier] = "Chef de chantier",
        [Technicien] = "Technicien",
    };

    /// <summary>Rôle d'ingénieur du projet (devis, ou pré-exécution et exécution).</summary>
    public static bool EstIngenieur(string fonction) => fonction is Ingenieur or IngenieurDevis;

    /// <summary>Fonctions tenues par une seule personne à la fois : affecter quelqu'un clôt l'affectation du précédent, gardée dans l'historique.</summary>
    public static bool UnSeulALaFois(string fonction) => EstIngenieur(fonction);

    /// <summary>Qualité exigée de la personne affectée à la fonction, ou null pour une fonction inconnue.</summary>
    public static string? Qualite(string fonction) => fonction switch
    {
        Ingenieur or IngenieurDevis => Droits.QualiteIngenieur,
        ChefChantier => Droits.QualiteChefChantier,
        Technicien => Droits.QualiteTechnicien,
        _ => null,
    };

    /// <summary>
    /// Affectations actives à clore quand <paramref name="userId"/> est affecté à <paramref name="fonction"/> : celles de la même fonction
    /// si elle n'admet qu'une personne. Les deux rôles d'ingénieur sont indépendants : le même ingénieur peut tenir les deux.
    /// </summary>
    public static IEnumerable<Affectation> AClore(IEnumerable<Affectation> actives, string fonction, Guid userId) =>
        UnSeulALaFois(fonction) ? actives.Where(a => a.Fonction == fonction && a.Fin == null && a.UserId != userId) : [];

    /// <summary>Motif de refus d'une affectation, ou null : la personne tient déjà ce rôle sur le projet.</summary>
    public static string? RefusAffecter(IEnumerable<Affectation> actives, string fonction, Guid userId, string nom) =>
        actives.Any(a => a.Fonction == fonction && a.UserId == userId && a.Fin == null)
            ? $"{nom} est déjà {(EstIngenieur(fonction) ? Labels[fonction].ToLowerInvariant() : "sur ce projet")}." : null;
}

/// <summary>Affectation d'une personne à un projet. Le retrait renseigne la date de fin et garde l'historique.</summary>
public class Affectation : Entity
{
    public Guid ProjetId { get; set; }
    public string Fonction { get; set; } = "";
    public Guid UserId { get; set; }
    public string UserNom { get; set; } = "";
    public DateOnly Debut { get; set; }
    public DateOnly? Fin { get; set; }
}
