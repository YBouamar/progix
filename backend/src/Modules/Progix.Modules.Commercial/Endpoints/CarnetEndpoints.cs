using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Carnet de commandes et prévisions de livraison (/api/commercial/carnet). Fichier du lot 10 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class CarnetEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
