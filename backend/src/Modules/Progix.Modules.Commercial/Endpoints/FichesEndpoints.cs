using Microsoft.AspNetCore.Routing;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Fiches commerciales  ( fiche, conditions par société, rattachement à un partenaire, portefeuille, chronologie:/api/commercial/fiches). Fichier du lot 5 : déjà branché dans CommercialModule au lot 0, il se remplit sans toucher au module.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class FichesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
    }
}
