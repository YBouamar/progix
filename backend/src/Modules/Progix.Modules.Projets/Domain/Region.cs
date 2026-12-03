using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Région de chantier (décidé le 2026-12-03) : créée librement, elle regroupe des chefs de chantier sous un chef de région.
/// Un chef de chantier appartient à une seule région ; une région a un seul chef de région.
/// </summary>
public class Region : Entity
{
    public string Nom { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
    public Guid? ChefRegionId { get; set; }
    public string? ChefRegionNom { get; set; }
}

/// <summary>Appartenance d'un chef de chantier à une région (une seule à la fois).</summary>
public class MembreRegion : Entity
{
    public Guid RegionId { get; set; }
    public Guid UserId { get; set; }
    public string UserNom { get; set; } = "";
}
