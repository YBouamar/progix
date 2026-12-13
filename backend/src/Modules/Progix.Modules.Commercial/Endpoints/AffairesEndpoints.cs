using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Affaires  ( pipeline, perte, comptes rendus, étude, prochaine action, liens et pièces, demande d'étude:/api/commercial/affaires). Fichier du lot 6 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class AffairesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
