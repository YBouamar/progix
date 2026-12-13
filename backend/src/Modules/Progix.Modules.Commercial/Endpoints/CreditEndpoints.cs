using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Crédit client  ( ouvertures de compte et demandes de plafond, par société:/api/commercial/ouvertures et /api/commercial/plafonds). Fichier du lot 7 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class CreditEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
