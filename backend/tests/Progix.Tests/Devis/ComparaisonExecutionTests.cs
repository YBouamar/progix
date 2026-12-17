using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Comparaison du devis validé à l'exécution (décidée le 2026-12-17) : torons, surface et prix, hausses signalées, motifs tracés.</summary>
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
    public void Torons_du_devis_un_tendon_par_ancrage_ou_deux_ancrages_par_tendon_si_la_dalle_double()
    {
        var sys = new[] { new SystemeLigne { Torons = 4, Ancrages = 10 }, new SystemeLigne { Torons = 2, Ancrages = 6 } };
        Assert.Equal(52, ComparaisonExecution.Torons(sys, doublerAncrages: false));
        Assert.Equal(26, ComparaisonExecution.Torons(sys, doublerAncrages: true));
        Assert.Equal(44, ComparaisonExecution.Torons([new SystemeCommandeResume(4, 11, 11, 230)]));
    }

    [Fact]
    public void La_commande_usine_fait_foi_sur_la_pre_execution_puis_rien_sans_l_une_ni_l_autre()
    {
        var devis = DevisValide();
        var pre = PreExecutions.Initialiser(devis, Guid.NewGuid(), [new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50)], "ing");
        var dalles = new[]
        {
            // D1 : commande usine de 11 tendons S4 (230 m), surface de la commande 104 m².
            new DalleResume(A, "D1", "RDC", 100, SurfaceCommande: 104, Commande: [new SystemeCommandeResume(4, 11, 11, 230)]),
            new DalleResume(B, "D2", "R+1", 50),
            new DalleResume(C, "D3", "R+2", 80),
        };
        var c = ComparaisonExecution.Comparer(devis, pre, dalles);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal(SourcesExecution.Commande, d1.Source);
        var (prix, montant) = ComparaisonExecution.PrixCommande([new SystemeCommandeResume(4, 11, 11, 230)], 104, 4, 100);
        Assert.Equal(montant, d1.Execution!.MontantHT);
        Assert.Equal(prix * 104m, montant);
        Assert.Equal((104m, 44), (d1.Execution.Surface, d1.Execution.Torons));
        Assert.True(d1.Hausse);
        // D2 : pas de commande, la pré-exécution (mêmes quantités que le devis) : aucun écart.
        var d2 = c.Dalles.Single(d => d.DalleId == B);
        Assert.Equal((SourcesExecution.PreExecution, 0m, 0), (d2.Source, d2.EcartPrix!.Value, d2.EcartTorons!.Value));
        // D3 : hors devis et sans exécution : rien à comparer, hors du total.
        Assert.False(c.Dalles.Single(d => d.DalleId == C).Comparable);
        Assert.Equal(devis.TotalHT, c.TotalDevis!.MontantHT);
        Assert.True(c.Hausse);
    }

    [Fact]
    public void Chaque_grandeur_qui_differe_donne_un_ecart_par_dalle_et_pour_le_projet()
    {
        var devis = DevisValide();
        var c = ComparaisonExecution.Comparer(devis, null,
            [new DalleResume(A, "D1", "RDC", 100, SurfaceCommande: 104, Commande: [new SystemeCommandeResume(4, 11, 11, 230)]), new DalleResume(B, "D2", "R+1", 50)]);
        var ecarts = ComparaisonExecution.Ecarts(c);
        Assert.Equal(3, ecarts.Count(e => e.DalleId == A));
        Assert.Equal(3, ecarts.Count(e => e.DalleId == Guid.Empty));
        Assert.True(ecarts.Single(e => e.DalleId == A && e.Nature == NaturesEcart.Prix).Hausse);
        Assert.Equal((40m, 44m), (ecarts.Single(e => e.DalleId == A && e.Nature == NaturesEcart.Torons).ValeurDevis, ecarts.Single(e => e.DalleId == A && e.Nature == NaturesEcart.Torons).ValeurExecution));
        Assert.DoesNotContain(ecarts, e => e.DalleId == B);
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
