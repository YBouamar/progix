using Microsoft.AspNetCore.Identity;

namespace Progix.Modules.Identity.Domain;

public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }

    /// <summary>Dates d'arrivée et de départ dans l'entreprise : elles donnent les mois travaillés de l'évaluation des dessinateurs.</summary>
    public DateOnly? DateArrivee { get; set; }
    public DateOnly? DateDepart { get; set; }

    /// <summary>
    /// Société pour laquelle la personne travaille (décidé le 2026-12-12) : elle ne voit et ne crée que ses projets, documents et stocks.
    /// Null : les deux sociétés.
    /// </summary>
    public string? Entite { get; set; }

    /// <summary>
    /// Suppression logique (commercial supprimé depuis le Paramétrage) : date et auteur sont tracés, le compte est désactivé, rien n'est effacé.
    /// Un compte supprimé ne se réactive pas par « Remettre » : il faut le restaurer explicitement.
    /// </summary>
    public DateTime? SupprimeLe { get; set; }
    public Guid? SupprimePar { get; set; }

    public bool EstSupprime => SupprimeLe is not null;
}

public class AppRole : IdentityRole<Guid>
{
    public string Label { get; set; } = string.Empty;
    public bool VoitMontants { get; set; }

    /// <summary>
    /// Fonction de référence d'une fonction créée : l'une des douze fonctions d'origine, dont elle prend les validations et les signatures.
    /// Null pour une fonction d'origine.
    /// </summary>
    public string? Base { get; set; }

    // Fonctions dynamiques : la fonction porte elle-même ses droits (table « droits »), ses qualités, son périmètre et sa page d'arrivée.

    /// <summary>Accès complet à tout : au moins une personne active doit toujours le garder.</summary>
    public bool AccesComplet { get; set; }

    /// <summary>Limitée aux projets, dalles ou devis affectés à la personne.</summary>
    public bool SeulementAffectations { get; set; }

    /// <summary>Qualités : listes de personnes où la fonction apparaît (ingénieur, dessinateur, chef de chantier...).</summary>
    public List<string> Qualites { get; set; } = [];

    public string? PageArrivee { get; set; }

    /// <summary>Vrai une fois les droits repris de l'ancien système (fonction d'origine ou fonction créée).</summary>
    public bool DroitsInitialises { get; set; }

    /// <summary>Version du catalogue avec laquelle les droits ont été repris (voir Droits.VersionCatalogue).</summary>
    public int VersionDroits { get; set; }

    /// <summary>Vrai dès que la fonction a été réglée dans l'écran « Fonctions et droits » : une nouvelle version du catalogue ne la reprend plus.</summary>
    public bool ReglageManuel { get; set; }
}

/// <summary>Niveau d'une fonction sur une fonctionnalité du catalogue (absent : aucun accès).</summary>
public class DroitFonction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoleId { get; set; }
    public string Fonctionnalite { get; set; } = string.Empty;
    public int Niveau { get; set; }
}

/// <summary>Niveau réglé d'une fonction sur un module, quand il s'écarte de celui de sa fonction de référence.</summary>
public class Habilitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoleId { get; set; }
    public string Module { get; set; } = string.Empty;
    public int Niveau { get; set; }
}
