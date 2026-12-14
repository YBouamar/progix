using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Xunit;

namespace Progix.Tests.Noyau;

/// <summary>Décision du 2026-12-14 : une page de chantier par activité, l'inspection sous Technique.</summary>
public class PagesParActiviteTests
{
    private static readonly string[] Services = ["renforcement", "reparation", "inspection"];

    [Fact]
    public void Sans_activite_toutes_les_prestations_sont_retenues() =>
        Assert.Equal(Services, InterventionsEndpoints.CodesRetenus(Services, null));

    [Theory]
    [InlineData("inspection")]
    [InlineData(" renforcement ")]
    public void Une_activite_demandee_ne_retient_qu_elle(string activite) =>
        Assert.Equal([activite.Trim()], InterventionsEndpoints.CodesRetenus(Services, activite));

    [Fact]
    public void Une_activite_qui_n_est_pas_une_prestation_ne_retient_rien() =>
        Assert.Empty(InterventionsEndpoints.CodesRetenus(Services, "dalles_alveolees"));

    [Fact]
    public void Les_zones_a_poser_se_filtrent_par_activite()
    {
        var projets = new[]
        {
            new Projet { Code = "A", Activite = "dalles_alveolees" },
            new Projet { Code = "B", Activite = "plancher_reticule" },
            new Projet { Code = "C", Activite = "dalles_alveolees" },
        }.AsQueryable();
        Assert.Equal(["A", "C"], ChantierZonesEndpoints.FiltreActivite(projets, "dalles_alveolees").Select(p => p.Code));
        Assert.Equal(3, ChantierZonesEndpoints.FiltreActivite(projets, null).Count());
        Assert.Empty(ChantierZonesEndpoints.FiltreActivite(projets, "charpente_beton"));
    }
}
