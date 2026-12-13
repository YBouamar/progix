using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>Balance âgée (lot 10, D14 et D15) : tranches depuis la date de facture, échu, « dont » jamais ajoutés, bons non facturés, recouvré 7 jours.</summary>
public class BalanceTests
{
    private static readonly DateOnly J = new(2026, 12, 13);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    private static PieceOuverte Facture(Guid client, int age, decimal reste, int? echeanceDans = 30, decimal effets = 0, string entite = Entites.Bbr, string source = SourcesPieces.Projets) =>
        new(source, TypesPiece.Facture, Guid.NewGuid(), "FAC", entite, client, null, J.AddDays(-age), echeanceDans is { } e ? J.AddDays(-age + e) : null, reste, effets);

    private static PieceOuverte Bon(Guid client, decimal ttc, string entite = Entites.Bbr) =>
        new(SourcesPieces.Projets, TypesPiece.BonNonFacture, Guid.NewGuid(), "BL", entite, client, null, J.AddDays(-3), null, ttc, 0);

    private static RetourImpaye Retour(Guid client, decimal montant, bool regularise = false, string entite = Entites.Bbr) =>
        new(SourcesPieces.Projets, Guid.NewGuid(), entite, client, null, "cheque", "N-1", montant, J.AddDays(-20), J.AddDays(-5), "provision", regularise);

    private static ReglementClient Reglement(Guid client, decimal montant, string mode, string source = SourcesPieces.Projets, DateOnly? echeance = null) =>
        new(source, Guid.NewGuid(), Entites.Bbr, client, null, J.AddDays(-2), mode, montant, echeance);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(19, 0)]
    [InlineData(20, 1)]
    [InlineData(39, 1)]
    [InlineData(40, 2)]
    [InlineData(60, 3)]
    [InlineData(90, 4)]
    [InlineData(120, 5)]
    [InlineData(179, 5)]
    [InlineData(180, 6)]
    [InlineData(800, 6)]
    public void L_age_tombe_dans_la_tranche_qui_commence_a_sa_borne(int jours, int rang) => Assert.Equal(rang, TranchesBalance.Rang(jours));

    [Fact]
    public void Le_total_est_la_somme_des_restes_positifs_plus_les_bons_non_factures()
    {
        var pieces = new[] { Facture(A, 5, 1000m), Facture(A, 45, 2000m), Facture(A, 200, 500m), Bon(A, 1200m), Facture(A, 10, -300m) };
        var l = Assert.Single(BalanceAgee.Calculer(pieces, [], [], J));
        Assert.Equal([1000m, 0, 2000m, 0, 0, 0, 500m], l.Solde.Tranches);
        Assert.Equal(1200m, l.Solde.BlNonFactures);
        Assert.Equal(4700m, l.Solde.Total);
        Assert.Equal(pieces.Where(p => p.ResteTTC > 0).Sum(p => p.ResteTTC), l.Solde.Total);
        Assert.Equal(500m, l.Solde.Plus60);
    }

    [Fact]
    public void L_echu_compte_les_factures_dont_l_echeance_est_passee()
    {
        var l = Assert.Single(BalanceAgee.Calculer([Facture(A, 45, 2000m, 30), Facture(A, 10, 1000m, 30), Facture(A, 30, 400m, 30), Facture(A, 70, 100m, null)], [], [], J));
        // Échue : 45 jours pour 30 de délai. L'échéance du jour même n'est pas passée ; sans échéance, rien d'échu.
        Assert.Equal(2000m, l.Solde.Echu);
    }

    [Fact]
    public void Les_impayes_et_les_effets_sont_des_dont_jamais_ajoutes_au_total()
    {
        var pieces = new[] { Facture(A, 30, 3000m, effets: 800m) };
        var l = Assert.Single(BalanceAgee.Calculer(pieces, [Retour(A, 1500m), Retour(A, 700m, regularise: true)], [], J));
        Assert.Equal(3000m, l.Solde.Total);
        Assert.Equal(1500m, l.Solde.DontImpayes);
        Assert.Equal(800m, l.Solde.DontEffets);
        Assert.Equal(1, l.Impayes);
    }

    [Fact]
    public void Un_dont_impayes_ne_depasse_jamais_le_total_de_la_ligne()
    {
        var l = Assert.Single(BalanceAgee.Calculer([Facture(A, 30, 1000m, effets: 5000m)], [Retour(A, 4000m)], [], J));
        Assert.Equal((1000m, 1000m, 1000m), (l.Solde.Total, l.Solde.DontImpayes, l.Solde.DontEffets));
        // Retour non régularisé sans facture ouverte (paiement d'avance) : la ligne paraît pour l'impayé, sans montant ajouté.
        var seul = Assert.Single(BalanceAgee.Calculer([], [Retour(B, 900m)], [], J));
        Assert.Equal((0m, 0m, 1), (seul.Solde.Total, seul.Solde.DontImpayes, seul.Impayes));
    }

    [Fact]
    public void Une_ligne_par_client_et_par_societe()
    {
        var lignes = BalanceAgee.Calculer([Facture(A, 5, 100m), Facture(A, 5, 200m, entite: Entites.Apt), Facture(B, 5, 50m)], [], [], J);
        Assert.Equal(3, lignes.Count);
        Assert.Equal(200m, lignes.Single(l => l.PartenaireId == A && l.Entite == Entites.Apt).Solde.Total);
    }

    [Fact]
    public void Le_recouvre_ecarte_les_effets_recus_de_la_post_tension_mais_pas_ceux_de_la_vente_directe()
    {
        var reglements = new[]
        {
            Reglement(A, 1000m, "virement"), Reglement(A, 500m, "effet"), Reglement(A, 300m, "effet", SourcesPieces.Negoce), Reglement(A, 200m, "cheque", SourcesPieces.Negoce),
        };
        var l = Assert.Single(BalanceAgee.Calculer([], [], reglements, J));
        Assert.Equal((1500m, 500m, 0m), (l.Recouvre7j, l.EffetsRecus7j, l.Solde.Total));
    }

    [Fact]
    public void Un_effet_de_la_post_tension_compte_dans_le_recouvre_a_son_echeance()
    {
        var reglements = new[] { Reglement(A, 400m, "effet", echeance: J), Reglement(A, 250m, "effet", echeance: J.AddDays(1)), Reglement(A, 100m, "effet") };
        var l = Assert.Single(BalanceAgee.Calculer([], [], reglements, J));
        Assert.Equal((400m, 350m), (l.Recouvre7j, l.EffetsRecus7j));
    }

    [Fact]
    public void Une_ligne_sans_total_ni_recouvrement_ni_impaye_disparait()
    {
        Assert.Empty(BalanceAgee.Calculer([Facture(A, 5, 0m), Facture(A, 5, -50m)], [Retour(A, 100m, regularise: true)], [], J));
    }

    [Fact]
    public void Le_plafond_n_alerte_que_s_il_est_fixe_et_depasse()
    {
        Assert.True(BalanceAgee.DepassePlafond(1001m, 1000m));
        Assert.False(BalanceAgee.DepassePlafond(1000m, 1000m));
        Assert.False(BalanceAgee.DepassePlafond(5000m, null));
        Assert.False(BalanceAgee.DepassePlafond(5000m, 0));
    }

    [Fact]
    public void Une_photo_rend_le_meme_solde_que_la_balance_du_jour()
    {
        var l = Assert.Single(BalanceAgee.Calculer([Facture(A, 5, 100m), Facture(A, 65, 200m, effets: 50m), Bon(A, 70m)], [Retour(A, 80m)], [], J));
        var s = l.Solde;
        var photo = new PhotoBalance
        {
            Moins20j = s.Tranches[0], De20a40j = s.Tranches[1], De40a60j = s.Tranches[2], De60a90j = s.Tranches[3], De90a120j = s.Tranches[4], De120a180j = s.Tranches[5],
            Plus180j = s.Tranches[6], Echu = s.Echu, DontImpayes = s.DontImpayes, DontEffets = s.DontEffets, BlNonFactures = s.BlNonFactures, Total = s.Total,
        };
        var relu = SoldeBalance.De(photo);
        Assert.Equal((s.Total, s.Plus60, s.DontImpayes), (relu.Total, relu.Plus60, relu.DontImpayes));
        Assert.Equal(photo.Total, relu.Total);
        Assert.Equal(370m, (SoldeBalance.Zero + relu).Total);
    }
}
