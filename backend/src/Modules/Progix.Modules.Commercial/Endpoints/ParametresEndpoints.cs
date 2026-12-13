using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Paramètres commerciaux  ( régions, équipe, listes, services des réclamations, concurrents, délais:/api/commercial/parametres). Fichier du lot 16 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ParametresEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
