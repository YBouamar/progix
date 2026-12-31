using System.Security.Claims;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

public class PerimetreIngenieurTests
{
    private static ClaimsPrincipal Personne(params string[] roles) => new(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "test"));

    [Fact]
    public void Seul_celui_qui_n_est_qu_ingenieur_est_limite_a_ses_projets()
    {
        Assert.True(PerimetreIngenieur.Restreint(Personne(Roles.Ingenieur)));
        foreach (var r in Roles.All.Where(r => r.Code != Roles.Ingenieur))
        {
            Assert.False(PerimetreIngenieur.Restreint(Personne(r.Code)));
            // Plusieurs fonctions : la plus large l'emporte.
            Assert.False(PerimetreIngenieur.Restreint(Personne(Roles.Ingenieur, r.Code)));
        }
    }

    [Fact]
    public void La_cle_d_une_route_ignore_les_contraintes_et_la_barre_finale() =>
        Assert.Equal("POST /api/projets/{id}/dalles/{did}/etapes/{n}", RoutesEcriture.Cle("POST", "/api/projets/{id:guid}/dalles/{did:guid}/etapes/{n:int}/"));

    [Fact]
    public void Aucune_route_n_est_a_la_fois_controlee_et_libre() => Assert.Empty(RoutesEcriture.Controlees.Keys.Intersect(RoutesEcriture.Libres.Keys));
}
