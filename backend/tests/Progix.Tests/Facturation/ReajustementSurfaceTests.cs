using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Facturation;

/// <summary>Réajustement de la surface à la facturation et surface d'exécution du bon de livraison (retours de l'équipe, 2026-12-17).</summary>
public class ReajustementSurfaceTests
{
    private static readonly Guid Dalle = Guid.NewGuid();
    private static readonly HashSet<Guid> Dalles = [Dalle];

    private static ReajustementInput R(decimal surface = 120m, string? type = TypesReajustement.DemandeClient, string? motif = "Débord ajouté", Guid? dalle = null) =>
        new(dalle ?? Dalle, surface, type, motif);

    [Fact]
    public void Sans_reajustement_rien_a_refuser()
    {
        Assert.Null(Reajustements.Verifier(null, Dalles));
        Assert.Null(Reajustements.Verifier([], Dalles));
    }

    [Theory]
    [InlineData(TypesReajustement.DemandeClient)]
    [InlineData(TypesReajustement.Interne)]
    [InlineData(TypesReajustement.Autre)]
    public void Les_trois_types_sont_acceptes(string type) => Assert.Null(Reajustements.Verifier([R(type: type)], Dalles));

    [Fact]
    public void Un_reajustement_en_moins_est_accepte() => Assert.Null(Reajustements.Verifier([R(surface: 80m)], Dalles));

    [Fact]
    public void Le_motif_est_obligatoire()
    {
        Assert.Equal("Le motif du réajustement de surface est obligatoire.", Reajustements.Verifier([R(motif: "  ")], Dalles));
        Assert.Equal("Le motif du réajustement de surface est obligatoire.", Reajustements.Verifier([R(motif: null)], Dalles));
    }

    [Fact]
    public void Type_inconnu_refuse() => Assert.StartsWith("Type de réajustement inconnu", Reajustements.Verifier([R(type: "remise")], Dalles));

    [Fact]
    public void Surface_nulle_ou_negative_refusee()
    {
        Assert.Equal("La surface réajustée doit être supérieure à zéro.", Reajustements.Verifier([R(surface: 0)], Dalles));
        Assert.Equal("La surface réajustée doit être supérieure à zéro.", Reajustements.Verifier([R(surface: -5)], Dalles));
    }

    [Fact]
    public void Dalle_hors_des_bons_ou_en_double_refusee()
    {
        Assert.Equal("Un réajustement porte sur une dalle absente des bons facturés.", Reajustements.Verifier([R(dalle: Guid.NewGuid())], Dalles));
        Assert.Equal("Une dalle ne reçoit qu'un réajustement de surface par facture.", Reajustements.Verifier([R(), R(surface: 130m)], Dalles));
    }

    [Fact]
    public void Ecart_du_reajustement()
    {
        var r = new ReajustementSurface { SurfaceOrigine = 180m, SurfaceReajustee = 175.5m };
        Assert.Equal(-4.5m, r.Ecart);
    }

    [Fact]
    public void Le_bon_affiche_la_surface_d_execution_et_garde_la_surface_facturable()
    {
        // Surface d'exécution : commandes usine de la dalle ; à défaut (zone sans commande), surface de la dalle.
        Assert.Equal(183.4m, LivraisonsEndpoints.SurfaceExecution(new DalleResume(Guid.NewGuid(), "APT-1", "", 180m, SurfaceCommande: 183.4m)));
        Assert.Equal(180m, LivraisonsEndpoints.SurfaceExecution(new DalleResume(Guid.NewGuid(), "APT-1", "", 180m)));
        Assert.Equal(180m, LivraisonsEndpoints.SurfaceExecution(new DalleResume(Guid.NewGuid(), "APT-1", "", 180m, SurfaceCommande: 0m)));

        // Bon émis avant la règle : il garde la surface imprimée à son émission.
        var ancien = new LigneLivraison { Surface = 180m };
        Assert.Equal(180m, ancien.SurfaceAffichee);
        var nouveau = new LigneLivraison { Surface = 180m, SurfaceExecution = 183.4m };
        Assert.Equal(183.4m, nouveau.SurfaceAffichee);
        Assert.Equal(180m, nouveau.Surface);
    }

    [Fact]
    public void Reference_interne_d_une_facture_sans_numero()
    {
        Assert.Equal("SN-00007-2026", FacturesEndpoints.ReferenceInterne("BBR", 2026, 7));
        Assert.Equal("facture-sn:BBR:2026", FacturesEndpoints.CleSansNumero("BBR", 2026));
    }
}
