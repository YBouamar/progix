using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Application.PiecesAffaires;

namespace Progix.Tests.Commercial;

/// <summary>Carnet de commandes (lot 10, D16) : commandé moins livré des pièces liées, « estimé, à relier », prévisions, visibilité.</summary>
public class CarnetTests
{
    private static readonly Guid Client = Guid.NewGuid();

    private static Affaire Affaire(decimal? caEstime = 400_000m) =>
        new() { Statut = StatutsAffaire.Accrochee, Entite = Entites.Bbr, Code = "AFF-00001-2026", Projet = "Résidence Atlas", CaEstime = caEstime };

    private static LienLu Projet(decimal? commandeHT, decimal livreHT, string etat = EtatsLien.Actif) =>
        new(new LienAffaire { Type = TypesPiece.Projet, CibleId = Guid.NewGuid() }, etat, null,
            commandeHT is { } c ? new CommandeProjet(Guid.NewGuid(), c, c * 1.2m, DateTime.UtcNow, [Guid.NewGuid()]) : null,
            new LivraisonsProjet(Guid.NewGuid(), Entites.Bbr, livreHT, 0, 0, []), [], []);

    private static CommandeVenteResume Commande(decimal totalHT, decimal livreHT, string etat = "ouvert", Guid? id = null, Guid? client = null, string entite = Entites.Bbr) =>
        new(id ?? Guid.NewGuid(), "CMD-1", entite, client ?? Client, null, null, new DateOnly(2026, 12, 1), etat, totalHT, livreHT, 0, false);

    private static LienLu Vente(string type, params CommandeVenteResume[] commandes) =>
        new(new LienAffaire { Type = type, CibleId = Guid.NewGuid() }, EtatsLien.Actif, null, null, null, [], commandes);

    private static Lecture Lire(Affaire a, params LienLu[] liens) =>
        new(a, Client, liens, new Pipeline.EtatPieces(liens.Length > 0, null, []));

    [Fact]
    public void Une_affaire_accrochee_sans_piece_compte_pour_son_CA_estime_a_relier()
    {
        var v = Carnet.Valoriser(Affaire(), Lire(Affaire()));
        Assert.Equal((OriginesCarnet.Estime, 400_000m, 0m, 400_000m), (v.Origine, v.Commande, v.Livre, v.Reste));
        Assert.Equal(0m, Carnet.Valoriser(Affaire(null), null).Commande);
    }

    [Fact]
    public void Le_commande_est_le_net_HT_des_devis_valides_et_des_commandes_de_vente_moins_le_livre()
    {
        var a = Affaire();
        var v = Carnet.Valoriser(a, Lire(a, Projet(300_000m, 120_000m), Vente(TypesPiece.CommandeVente, Commande(50_000m, 10_000m))));
        Assert.Equal((OriginesCarnet.Pieces, 350_000m, 130_000m, 220_000m), (v.Origine, v.Commande, v.Livre, v.Reste));
    }

    [Fact]
    public void Commandes_annulees_pieces_d_un_autre_client_ou_societe_et_liens_inactifs_ne_comptent_pas()
    {
        var a = Affaire();
        var v = Carnet.Valoriser(a, Lire(a,
            Projet(300_000m, 0, EtatsLien.AutreClient),
            Projet(200_000m, 0, EtatsLien.Supprime),
            Vente(TypesPiece.CommandeVente, Commande(10_000m, 0, "annule"), Commande(20_000m, 0, client: Guid.NewGuid()), Commande(30_000m, 0, entite: Entites.Apt))));
        // Rien ne compte : l'affaire retombe sur son CA estimé.
        Assert.Equal((OriginesCarnet.Estime, 400_000m), (v.Origine, v.Commande));
    }

    [Fact]
    public void Un_projet_sans_devis_valide_ne_compte_pas()
    {
        var a = Affaire();
        Assert.Equal(OriginesCarnet.Estime, Carnet.Valoriser(a, Lire(a, Projet(null, 0))).Origine);
    }

    [Fact]
    public void Une_commande_lue_par_le_lien_de_son_devis_et_par_son_propre_lien_ne_compte_qu_une_fois()
    {
        var a = Affaire();
        var id = Guid.NewGuid();
        var v = Carnet.Valoriser(a, Lire(a, Vente(TypesPiece.DevisVente, Commande(80_000m, 20_000m, id: id)), Vente(TypesPiece.CommandeVente, Commande(80_000m, 20_000m, id: id))));
        Assert.Equal((80_000m, 20_000m), (v.Commande, v.Livre));
    }

    [Fact]
    public void Le_reste_a_livrer_n_est_jamais_negatif()
    {
        var a = Affaire();
        Assert.Equal(0m, Carnet.Valoriser(a, Lire(a, Projet(100_000m, 104_000m))).Reste);
    }

    [Fact]
    public void Une_affaire_que_ses_pieces_prouvent_entierement_livree_sort_du_carnet()
    {
        var a = Affaire();
        Assert.True(Carnet.EntierementLivree(new Lecture(a, Client, [], new Pipeline.EtatPieces(true, null, [new Pipeline.Commande(new DateOnly(2026, 1, 1), true)]))));
        Assert.False(Carnet.EntierementLivree(new Lecture(a, Client, [], new Pipeline.EtatPieces(true, null, [new Pipeline.Commande(new DateOnly(2026, 1, 1), false)]))));
        Assert.False(Carnet.EntierementLivree(null));
    }

    [Fact]
    public void La_grille_couvre_le_mois_en_cours_et_les_cinq_suivants_par_dela_l_annee()
    {
        var g = Carnet.Grille(new DateOnly(2026, 10, 31));
        Assert.Equal([(2026, 10), (2026, 11), (2026, 12), (2027, 1), (2027, 2), (2027, 3)], g);
    }

    [Fact]
    public void Les_trois_derniers_mois_complets_precedent_le_mois_en_cours()
    {
        Assert.Equal((new DateOnly(2025, 10, 1), new DateOnly(2025, 12, 31)), Carnet.TroisDerniersMois(new DateOnly(2026, 1, 15)));
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30)), Carnet.TroisDerniersMois(new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void La_visibilite_est_le_reste_divise_par_le_CA_mensuel_moyen_et_nulle_sans_CA()
    {
        Assert.Equal(2.5m, Carnet.Visibilite(250_000m, 300_000m));
        Assert.Null(Carnet.Visibilite(250_000m, 0));
        Assert.Null(Carnet.Visibilite(250_000m, -10m));
    }

    [Fact]
    public void Les_previsions_se_lisent_par_mois_au_dela_et_le_non_planifie_est_le_reste_non_prevu()
    {
        var grille = Carnet.Grille(new DateOnly(2026, 12, 13));
        LivraisonPrevue P(int annee, int mois, decimal montant) => new() { Annee = annee, Mois = mois, Montant = montant };
        var (parMois, apres, nonPlanifie) = Carnet.Prevoir(100_000m, [P(2026, 11, 999m), P(2026, 12, 20_000m), P(2027, 2, 30_000m), P(2027, 9, 10_000m)], grille);
        Assert.Equal([20_000m, 0, 30_000m, 0, 0, 0], parMois);
        Assert.Equal(10_000m, apres);
        Assert.Equal(40_000m, nonPlanifie);
        // Prévu au-delà du reste : rien de non planifié.
        Assert.Equal(0m, Carnet.Prevoir(10_000m, [P(2026, 12, 20_000m)], grille).NonPlanifie);
    }
}
