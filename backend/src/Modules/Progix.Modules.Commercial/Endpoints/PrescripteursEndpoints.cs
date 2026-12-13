using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Prescripteurs (partenaires de tout type) et concurrents (/api/commercial/prescripteurs). Fichier du lot 5 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class PrescripteursEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
