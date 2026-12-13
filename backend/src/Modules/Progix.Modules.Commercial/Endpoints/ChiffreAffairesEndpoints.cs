using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// CA commercial HT réalisé, prévisions par région et décade, suivi, CA sur cinq ans et historique (/api/commercial/chiffre-affaires). Fichier du lot 9a : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ChiffreAffairesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
