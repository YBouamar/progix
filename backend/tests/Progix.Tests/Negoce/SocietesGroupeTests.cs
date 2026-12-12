using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Negoce;

/// <summary>Lot 2 BECOMAR : fiches « société du groupe » reprises du Paramétrage.</summary>
public class SocietesGroupeTests
{
    [Fact]
    public void BECOMAR_cede_a_AFRICA_PT()
    {
        Assert.Equal(Entites.Bbr, CessionGroupe.Vendeur);
        Assert.Equal(Entites.Apt, CessionGroupe.Acheteur);
        Assert.True(Entites.Labels.ContainsKey(CessionGroupe.Vendeur) && Entites.Labels.ContainsKey(CessionGroupe.Acheteur));
    }

    [Fact]
    public void L_identite_reprend_le_siege_comme_adresse_et_les_identifiants_legaux()
    {
        var e = ParametresEntite.Defauts().Single(x => x.Code == Entites.Apt);
        var s = SocietesGroupe.Identite(e);
        Assert.Equal(e.RaisonSociale, s.RaisonSociale);
        Assert.Equal(e.Siege, s.Adresse);
        Assert.Equal((e.Ice, e.Rc, e.IdentifiantFiscal, e.Patente), (s.Ice, s.Rc, s.IdentifiantFiscal, s.Patente));
    }
}
