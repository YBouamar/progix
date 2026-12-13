using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Rapport hebdomadaire Excel de la direction commerciale (/api/commercial/rapport.xlsx). Fichier du lot 9b : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class RapportEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
