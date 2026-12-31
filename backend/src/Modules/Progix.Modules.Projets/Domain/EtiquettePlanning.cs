using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Étiquette de couleur posée sur les demandes du planning (décidé le 2026-12-31). La couleur est un code d'une palette fixe, jamais un style saisi.</summary>
public class EtiquettePlanning : Entity
{
    public const int LibelleMax = 40;
    /// <summary>Les mêmes codes que la palette de l'écran (planning/etiquettes.tsx).</summary>
    public static readonly string[] Couleurs = ["rouge", "orange", "jaune", "vert", "turquoise", "bleu", "violet", "rose", "marron", "gris"];

    public string Libelle { get; set; } = "";
    public string Couleur { get; set; } = "gris";
}

/// <summary>Étiquette portée par une demande.</summary>
public class EtiquetteDemande
{
    public Guid DemandeId { get; set; }
    public Guid EtiquetteId { get; set; }
}
