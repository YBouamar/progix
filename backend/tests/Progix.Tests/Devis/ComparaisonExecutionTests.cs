using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Comparaison du devis validé à la commande usine (décidée le 2026-12-17) : torons, surface et prix, hausses signalées, motifs tracés.</summary>
public class ComparaisonExecutionTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly DateTime T0 = new(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);

    private static DevisEntete DevisValide()
    {
        var d = new DevisEntete
        {
            Numero = "DEV-00031-2026", Version = 1, Etat = EtatsDevis.Valide, Forfait = 100,
            Lignes =
            [
                new LigneDevis { DalleId = A, Reference = "D1", Surface = 100, RatioActif = 4, Systemes = [new SystemeLigne { Torons = 4, Ancrages = 10, Gaine = 200 }] },
                new LigneDevis { DalleId = B, Reference = "D2", Surface = 50, RatioActif = 3, Systemes = [new SystemeLigne { Torons = 2, Ancrages = 6, Gaine = 60 }] },
            ],
        };
        foreach (var l in d.Lignes) { l.PrixM2 = Calcul.PrixM2(l, d.Forfait); l.MontantHT = l.PrixM2 * l.Surface; }
        d.TotalHT = d.Lignes.Sum(l => l.MontantHT);
        return d;
    }

    [Fact]
    public void La_formule_sur_des_systemes_est_celle_de_la_ligne_de_devis()
    {
        var l = DevisValide().Lignes[0];
        Assert.Equal(Calcul.PrixM2(l, 100), Calcul.PrixM2(l.Systemes, l.Surface, l.RatioActif, 100));
        Assert.Equal(0, Calcul.PrixM2(l.Systemes, 0, l.RatioActif, 100));
    }

    [Fact]
    public void Torons_du_devis_un_tendon_par_ancrage_ou_deux_ancrages_par_tendon_si_la_dalle_double()
    {
        var sys = new[] { new SystemeLigne { Torons = 4, Ancrages = 10 }, new SystemeLigne { Torons = 2, Ancrages = 6 } };
        Assert.Equal(52, ComparaisonExecution.Torons(sys, doublerAncrages: false));
        Assert.Equal(26, ComparaisonExecution.Torons(sys, doublerAncrages: true));
        Assert.Equal(44, ComparaisonExecution.Torons([new SystemeCommandeResume(4, 11, 11, 230)]));
    }

    [Fact]
    public void La_commande_usine_fait_l_execution_et_rien_sans_commande()
    {
        var devis = DevisValide();
        var dalles = new[]
        {
            // D1 : commande usine de 11 tendons S4 (230 m), surface de la commande 104 m².
            new DalleResume(A, "D1", "RDC", 100, SurfaceCommande: 104, Commande: [new SystemeCommandeResume(4, 11, 11, 230)]),
            // D2 : au devis, sans commande : rien à comparer.
            new DalleResume(B, "D2", "R+1", 50),
            // D3 : hors devis, avec commande : montrée sans écart, hors du total.
            new DalleResume(C, "D3", "R+2", 80, Commande: [new SystemeCommandeResume(2, 4, 4, 40)]),
        };
        var c = ComparaisonExecution.Comparer(devis, null, dalles);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal(SourcesExecution.Commande, d1.Source);
        var (prix, montant) = ComparaisonExecution.PrixCommande([new SystemeCommandeResume(4, 11, 11, 230)], 104, 4, 100);
        Assert.Equal(montant, d1.Execution!.MontantHT);
        Assert.Equal(prix * 104m, montant);
        Assert.Equal((104m, 44), (d1.Execution.Surface, d1.Execution.Torons));
        Assert.True(d1.Hausse);
        Assert.False(c.Dalles.Single(d => d.DalleId == B).Comparable);
        var d3 = c.Dalles.Single(d => d.DalleId == C);
        Assert.False(d3.Comparable);
        Assert.Equal(80m, d3.Execution!.Surface);
        // Le total ne prend que les dalles comparables : D1.
        Assert.Equal(devis.Lignes[0].MontantHT, c.TotalDevis!.MontantHT);
        Assert.True(c.Hausse);
    }

    [Fact]
    public void Sans_commande_ni_devis_comparable_pas_de_total()
    {
        var c = ComparaisonExecution.Comparer(DevisValide(), null, [new DalleResume(A, "D1", "RDC", 100)]);
        Assert.Null(c.TotalDevis);
        Assert.False(c.Hausse);
        Assert.Empty(ComparaisonExecution.Ecarts(c));
    }

    [Fact]
    public void Chaque_grandeur_qui_differe_donne_un_ecart_par_dalle_et_pour_le_projet()
    {
        var c = ComparaisonExecution.Comparer(DevisValide(), null,
            [new DalleResume(A, "D1", "RDC", 100, SurfaceCommande: 104, Commande: [new SystemeCommandeResume(4, 11, 11, 230)]), new DalleResume(B, "D2", "R+1", 50)]);
        var ecarts = ComparaisonExecution.Ecarts(c);
        Assert.Equal(3, ecarts.Count(e => e.DalleId == A));
        Assert.Equal(3, ecarts.Count(e => e.DalleId == Guid.Empty));
        Assert.True(ecarts.Single(e => e.DalleId == A && e.Nature == NaturesEcart.Prix).Hausse);
        var torons = ecarts.Single(e => e.DalleId == A && e.Nature == NaturesEcart.Torons);
        Assert.Equal((40m, 44m), (torons.ValeurDevis, torons.ValeurExecution));
        Assert.DoesNotContain(ecarts, e => e.DalleId == B);
    }

    [Fact]
    public void Une_commande_conforme_au_devis_ne_donne_aucun_ecart()
    {
        // Mêmes quantités que la ligne D1 : 10 tendons S4, 200 m de gaine, même surface.
        var c = ComparaisonExecution.Comparer(DevisValide(), null, [new DalleResume(A, "D1", "RDC", 100, Commande: [new SystemeCommandeResume(4, 10, 10, 200)])]);
        Assert.Empty(ComparaisonExecution.Ecarts(c));
    }

    [Fact]
    public void Une_baisse_de_prix_n_est_pas_signalee()
    {
        var e = new EcartExecution { Nature = NaturesEcart.Prix, ValeurDevis = 1000, ValeurExecution = 900, Actif = true };
        Assert.False(e.ASignaler);
        Assert.False(new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.Commande, 1000, 900).Hausse);
    }

    [Fact]
    public void Releve_cree_met_a_jour_et_clot_les_ecarts()
    {
        var projet = Guid.NewGuid();
        var existants = new List<EcartExecution>();
        var nouveaux = ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.Commande, 1000, 1200)], T0);
        var e = Assert.Single(nouveaux);
        Assert.True(e.ASignaler);
        existants.Add(e);

        // Un motif couvre la hausse : plus d'avis.
        e.Motifs.Add(new MotifEcart { Le = T0, Par = "cp", Texte = "Plans modifiés par le BET", ValeurDevis = 1000, ValeurExecution = 1200 });
        Assert.False(e.ASignaler);

        // Mêmes valeurs : rien ne bouge.
        Assert.Empty(ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.Commande, 1000, 1200)], T0.AddHours(1)));
        Assert.Equal(T0, e.DetecteLe);

        // L'exécution monte encore : l'écart est relevé de nouveau, le motif ne le couvre plus.
        ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.Commande, 1000, 1300)], T0.AddHours(2));
        Assert.Equal((T0.AddHours(2), true), (e.DetecteLe, e.ASignaler));

        // L'écart disparaît : il est clos, son motif reste dans l'historique.
        ComparaisonExecution.Relever(projet, existants, [], T0.AddHours(3));
        Assert.False(e.Actif);
        Assert.False(e.ASignaler);
        Assert.Single(e.Motifs);
    }

    /// <summary>Pré-exécution de départ (mêmes quantités que le devis) sur les dalles D1 et D2.</summary>
    private static PreExecution Pre(DevisEntete devis, params DalleResume[] dalles) => PreExecutions.Initialiser(devis, Guid.NewGuid(), dalles, "ing");

    [Fact]
    public void Sans_commande_la_pre_execution_fait_l_execution()
    {
        var devis = DevisValide();
        var dalles = new[] { new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50) };
        var pre = Pre(devis, dalles);
        // D2 : 2 ancrages S2 de plus en pré-exécution, soit un tendon de 2 torons de plus.
        var l2 = pre.Lignes.Single(l => l.DalleId == B);
        l2.Systemes = [new SystemeLigne { Torons = 2, Ancrages = 8, Gaine = 60 }];
        PreExecutions.Recalculer(pre);
        var c = ComparaisonExecution.Comparer(devis, pre, dalles);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal((SourcesExecution.PreExecution, 0m, 0), (d1.Source, d1.EcartPrix!.Value, d1.EcartTorons!.Value));
        var d2 = c.Dalles.Single(d => d.DalleId == B);
        Assert.Equal(SourcesExecution.PreExecution, d2.Source);
        Assert.Equal(4, d2.EcartTorons);
        Assert.Equal(l2.MontantHT - devis.Lignes[1].MontantHT, d2.EcartPrix);
        Assert.True(d2.Hausse);
        var ecarts = ComparaisonExecution.Ecarts(c);
        Assert.All(ecarts, e => Assert.Equal(SourcesExecution.PreExecution, e.Source));
        Assert.True(ecarts.Single(e => e.DalleId == Guid.Empty && e.Nature == NaturesEcart.Prix).Hausse);
    }

    [Fact]
    public void La_commande_usine_fait_foi_sur_la_pre_execution_et_prend_son_ratio_actif_et_sa_surface()
    {
        var devis = DevisValide();
        var pre = Pre(devis, new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50));
        var l1 = pre.Lignes.Single(l => l.DalleId == A);
        l1.RatioActif = 5;
        PreExecutions.SaisirSurface(l1, 102, 100);
        PreExecutions.Recalculer(pre);
        var commande = new[] { new SystemeCommandeResume(4, 10, 10, 200) };
        var c = ComparaisonExecution.Comparer(devis, pre,
            [new DalleResume(A, "D1", "RDC", 100, Commande: commande), new DalleResume(B, "D2", "R+1", 50)]);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal(SourcesExecution.Commande, d1.Source);
        // Sans surface sur la commande : celle de la pré-exécution ; ratio actif de la pré-exécution.
        Assert.Equal(ComparaisonExecution.PrixCommande(commande, 102, 5, devis.Forfait).MontantHT, d1.Execution!.MontantHT);
        Assert.Equal(102m, d1.Execution.Surface);
        // Total : D1 par la commande, D2 par la pré-exécution.
        var total = ComparaisonExecution.Ecarts(c).Where(e => e.DalleId == Guid.Empty).ToList();
        Assert.NotEmpty(total);
        Assert.All(total, e => Assert.Equal(SourcesExecution.Mixte, e.Source));
    }

    [Fact]
    public void Les_torons_de_la_pre_execution_suivent_la_case_doubler_les_ancrages()
    {
        var devis = DevisValide();
        var pre = Pre(devis, new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50));
        // D1 double ses ancrages : 10 ancrages S4 = 5 tendons de 4 torons, au devis comme en pré-exécution.
        var c = ComparaisonExecution.Comparer(devis, pre, [new DalleResume(A, "D1", "RDC", 100, DoublerAncrages: true), new DalleResume(B, "D2", "R+1", 50)]);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal((20, 20), (d1.Devis!.Torons, d1.Execution!.Torons));
    }

    [Fact]
    public void Surface_saisie_dans_la_pre_execution_gardee_seulement_si_elle_differe_de_la_dalle()
    {
        var l = new LignePreExecution { Surface = 100 };
        PreExecutions.SaisirSurface(l, 104.5m, 100);
        Assert.Equal((104.5m, (decimal?)104.5m), (l.Surface, l.SurfaceSaisie));
        PreExecutions.SaisirSurface(l, 100, 100);
        Assert.Null(l.SurfaceSaisie);
        PreExecutions.SaisirSurface(l, 0, 100);
        Assert.Equal((100m, (decimal?)null), (l.Surface, l.SurfaceSaisie));

        // La surface saisie résiste à la synchronisation avec les dalles du projet.
        var p = new PreExecution { Lignes = [new LignePreExecution { DalleId = A, SurfaceSaisie = 110 }] };
        PreExecutions.Synchroniser(p, [new DalleResume(A, "D1", "RDC", 100)]);
        Assert.Equal(110m, p.Lignes[0].Surface);
    }
}
