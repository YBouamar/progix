using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Tableau de bord de l'activité commerciale (/api/commercial/tableau-de-bord). Fichier du lot 9b : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class TableauDeBordEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
