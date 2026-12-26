using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

public static class Fonctions
{
    /// <summary>Ingénieur d'exécution.</summary>
    public const string Ingenieur = "ingenieur";
    /// <summary>Ingénieur d'étude (2026-12-26) : un seul par projet, et l'ingénieur de ses devis en brouillon.</summary>
    public const string IngenieurEtude = "ingenieur_etude";
    public const string ChefChantier = "chef_chantier";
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
    /// <summary>Qui a affecté, puis retiré ; vides pour une affectation d'avant le 2026-12-26.</summary>
    public string? AffectePar { get; set; }
    public string? RetirePar { get; set; }
}
