using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Domain;

/// <summary>Bon de livraison. Une fois émis, il ne se modifie pas et ne se supprime pas.</summary>
public class BonLivraison : Entity
{
    /// <summary>Projet Poutre : chaque dalle se livre quantité 1, sans surface. Figé à l'émission.</summary>
    public bool ParPoutres { get; set; }
    /// <summary>Numéro BL-XXXXX-AAAA, attribué à l'émission.</summary>
    public string Numero { get; set; } = "";

    /// <summary>Entité émettrice : chaque entité a sa propre numérotation.</summary>
    public string Entite { get; set; } = "";

    /// <summary>Numéro porté avant une réaffectation du projet à une autre entité.</summary>
    public string? AncienNumero { get; set; }
    public Guid ProjetId { get; set; }
    public DateOnly DateLivraison { get; set; }
    /// <summary>Surface des dalles (décision du 2026-11-22).</summary>
    public decimal Surface { get; set; }

    /// <summary>
    /// Surface d'exécution, affichée sur le bon (écran et PDF, 2026-12-17) et facturée par défaut : surface totale des commandes usine non annulées
    /// des dalles, celle de la dalle à défaut. Figée à l'émission. Null pour un bon émis avant cette règle : il garde <see cref="Surface"/>.
    /// </summary>
    public decimal? SurfaceExecution { get; set; }

    public decimal SurfaceAffichee => SurfaceExecution ?? Surface;
    public string EmisPar { get; set; } = "";

    // Signature électronique par mot de passe : obligatoire avant d'imprimer ou d'envoyer le bon.
    public string? SignePar { get; set; }
    public DateTime? SigneLe { get; set; }
    public string? Jeton { get; set; }

    /// <summary>Un bon de livraison ne peut être facturé qu'une fois.</summary>
    public Guid? FactureId { get; set; }
    public List<LigneLivraison> Lignes { get; set; } = [];
}

/// <summary>Dalle livrée. Une dalle ne figure que sur un seul bon de livraison.</summary>
public class LigneLivraison : Entity
{
    public Guid BonLivraisonId { get; set; }
    public Guid DalleId { get; set; }
    public int Ordre { get; set; }
    public string Reference { get; set; } = "";
    public string Emplacement { get; set; } = "";
    /// <summary>Surface de la dalle.</summary>
    public decimal Surface { get; set; }

    /// <summary>Surface d'exécution de la dalle (commandes usine), figée sur le bon ; null pour un bon émis avant le 2026-12-17.</summary>
    public decimal? SurfaceExecution { get; set; }

    public decimal SurfaceAffichee => SurfaceExecution ?? Surface;
}

public class Compteur
{
    public string Cle { get; set; } = "";
    public int Valeur { get; set; }
}
