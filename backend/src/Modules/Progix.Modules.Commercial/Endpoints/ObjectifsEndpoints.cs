using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Objectifs et statistiques par commercial (réalisation, conversion, entonnoir, motifs de perte) (/api/commercial/objectifs). Fichier du lot 9a : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ObjectifsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
