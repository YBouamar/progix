using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Domain;

/// <summary>Bon de livraison. Une fois émis, il ne se modifie pas et ne se supprime pas.</summary>
public class BonLivraison : Entity
{
    /// <summary>Numéro BL-XXXXX-AAAA, attribué à l'émission.</summary>
    public string Numero { get; set; } = "";

    /// <summary>Entité émettrice : chaque entité a sa propre numérotation.</summary>
    public string Entite { get; set; } = "";

    /// <summary>Numéro porté avant une réaffectation du projet à une autre entité.</summary>
    public string? AncienNumero { get; set; }
    public Guid ProjetId { get; set; }
    public DateOnly DateLivraison { get; set; }
    /// <summary>Surface facturable (celle des dalles, décision du 2026-11-22), reprise par la facture.</summary>
    public decimal Surface { get; set; }

    /// <summary>
    /// Surface d'exécution affichée sur le bon (écran et PDF, 2026-12-17) : surface totale des commandes usine non annulées des dalles,
    /// celle de la dalle à défaut. Null pour un bon émis avant cette règle : il affiche <see cref="Surface"/>.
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

    /// <summary>Bon d'intervention d'un projet de service (lot 5) : remplace le bon de livraison pour les zones terminées, numéroté BI.</summary>
    public bool Intervention { get; set; }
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
    /// <summary>Surface facturable de la dalle.</summary>
    public decimal Surface { get; set; }

    /// <summary>Surface d'exécution de la dalle (commandes usine), affichée sur le bon ; null pour un bon émis avant le 2026-12-17.</summary>
    public decimal? SurfaceExecution { get; set; }

    public decimal SurfaceAffichee => SurfaceExecution ?? Surface;
}

public class Compteur
{
    public string Cle { get; set; } = "";
    public int Valeur { get; set; }
}
