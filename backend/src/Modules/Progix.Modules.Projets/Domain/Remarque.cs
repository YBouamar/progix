using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Remarque signée et datée. Toute modification ou suppression reste tracée.</summary>
public class Remarque : Entity
{
    public Guid ProjetId { get; set; }
    public Guid AuteurId { get; set; }
    public string AuteurNom { get; set; } = "";
    public string AuteurRole { get; set; } = "";
    public string Texte { get; set; } = "";
    /// <summary>Trace écrite par l'application (forçage, réaffectation, extraction) : montrée comme un message système, elle ne se modifie pas.</summary>
    public bool Systeme { get; set; }
    public string? ModifiePar { get; set; }
    public DateTime? ModifieLe { get; set; }
    public bool Supprime { get; set; }
    public string? SupprimePar { get; set; }
    public DateTime? SupprimeLe { get; set; }
    public List<RemarqueTrace> Traces { get; set; } = [];
}

/// <summary>
/// Dernière lecture de la messagerie d'un projet par une personne (décidé le 2026-12-22). Sans ligne, la mise en service de la messagerie fait foi :
/// l'historique d'avant est considéré comme lu (ligne d'identifiants vides, posée par la migration).
/// </summary>
public class LectureRemarques
{
    public Guid ProjetId { get; set; }
    public Guid UserId { get; set; }
    public DateTime LuLe { get; set; }
}

public class RemarqueTrace : Entity
{
    public Guid RemarqueId { get; set; }
    /// <summary>« modification » ou « suppression ».</summary>
    public string Action { get; set; } = "";
    public string AncienTexte { get; set; } = "";
    public string Par { get; set; } = "";
}
