using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Validations  ( demandes à traiter selon les droits, mes demandes en cours:/api/commercial/validations). Fichier du lot 7 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class ValidationsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
