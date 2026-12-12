using System.Security.Claims;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Personne d'une seule société (décidé le 2026-12-12) : elle ne voit que les documents de sa société.</summary>
public class EntiteImposeeTests
{
    private static ClaimsPrincipal Personne(string? entite) =>
        new(new ClaimsIdentity(entite is null ? [] : [new Claim(Droits.ClaimEntite, entite)], "test"));

    [Fact]
    public void Sans_societe_imposee_tout_est_visible()
    {
        var u = Personne(null);
        Assert.Null(u.EntiteImposee());
        Assert.Equal(Entites.Bbr, u.FiltreEntite(Entites.Bbr));
        Assert.True(u.VoitEntite(Entites.Apt) && u.VoitEntite(Entites.Bbr));
    }

    [Fact]
    public void La_societe_imposee_l_emporte_sur_le_filtre_demande()
    {
        var u = Personne(Entites.Apt);
        Assert.Equal(Entites.Apt, u.FiltreEntite(Entites.Bbr));
        Assert.Equal(Entites.Apt, u.FiltreEntite(null));
        Assert.True(u.VoitEntite(Entites.Apt));
        Assert.False(u.VoitEntite(Entites.Bbr));
    }
}
