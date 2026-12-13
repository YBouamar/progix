using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Réclamations  ( création, traitement, vérification, analyse, réaffectation, suivi:/api/commercial/reclamations). Fichier du lot 8 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ReclamationsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
