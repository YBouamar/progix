using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Prospects  ( liste, création, qualification, import (aperçu puis confirmation, trame), export Excel:/api/commercial/prospects). Fichier du lot 5 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ProspectsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
