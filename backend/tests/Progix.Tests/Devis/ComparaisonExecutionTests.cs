using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Comparaison du devis validé à la pré-exécution (2026-12-17, sans la commande usine depuis le 2026-12-22) : quantités et prix, hausses signalées, motifs tracés.</summary>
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
    }

    [Fact]
    public void Sans_pre_execution_rien_a_comparer_meme_avec_une_commande_usine()
    {
        var c = ComparaisonExecution.Comparer(DevisValide(), null, [new DalleResume(A, "D1", "RDC", 100, SurfaceCommande: 104)]);
        Assert.Null(c.TotalDevis);
        Assert.False(c.Hausse);
        Assert.Empty(ComparaisonExecution.Ecarts(c));
    }

    [Fact]
    public void Une_baisse_de_prix_n_est_pas_signalee()
    {
        var e = new EcartExecution { Nature = NaturesEcart.Prix, ValeurDevis = 1000, ValeurExecution = 900, Actif = true };
        Assert.False(e.ASignaler);
        Assert.False(new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.PreExecution, 1000, 900).Hausse);
    }

    [Fact]
    public void Releve_cree_met_a_jour_et_clot_les_ecarts()
    {
        var projet = Guid.NewGuid();
        var existants = new List<EcartExecution>();
        var nouveaux = ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.PreExecution, 1000, 1200)], T0);
        var e = Assert.Single(nouveaux);
        Assert.True(e.ASignaler);
        existants.Add(e);

        // Un motif couvre la hausse : plus d'avis.
        e.Motifs.Add(new MotifEcart { Le = T0, Par = "cp", Texte = "Plans modifiés par le BET", ValeurDevis = 1000, ValeurExecution = 1200 });
        Assert.False(e.ASignaler);

        // Mêmes valeurs : rien ne bouge.
        Assert.Empty(ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.PreExecution, 1000, 1200)], T0.AddHours(1)));
        Assert.Equal(T0, e.DetecteLe);

        // L'exécution monte encore : l'écart est relevé de nouveau, le motif ne le couvre plus.
        ComparaisonExecution.Relever(projet, existants, [new EcartCalcule(A, NaturesEcart.Prix, SourcesExecution.PreExecution, 1000, 1300)], T0.AddHours(2));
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
    public void L_ecart_vaut_devis_moins_pre_execution_sur_chaque_grandeur()
    {
        var devis = DevisValide();
        // D3 est ajoutée après le devis : montrée sans écart, hors du total.
        var dalles = new[] { new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50), new DalleResume(C, "D3", "R+2", 80) };
        var pre = Pre(devis, dalles);
        // D2 plus chère : 2 ancrages S2 et 1 kg/m² de plus, sur 52 m².
        var l2 = pre.Lignes.Single(l => l.DalleId == B);
        l2.Systemes = [new SystemeLigne { Torons = 2, Ancrages = 8, Gaine = 60 }];
        l2.RatioActif = 4;
        PreExecutions.SaisirSurface(l2, 52, 50);
        PreExecutions.Recalculer(pre);
        var c = ComparaisonExecution.Comparer(devis, pre, dalles);
        Assert.Equal(new MesureDalle(0, 0, 0), c.Dalles.Single(d => d.DalleId == A).Ecart);
        var d2 = c.Dalles.Single(d => d.DalleId == B);
        Assert.Equal((-2m, -4, -1m), (d2.Ecart!.Surface, d2.Ecart.Torons, d2.Ecart.RatioActif));
        Assert.Equal(devis.Lignes[1].MontantHT - l2.MontantHT, d2.Ecart.MontantHT);
        Assert.Equal(devis.Lignes[1].PrixM2 - l2.PrixM2, d2.Ecart.PrixM2);
        Assert.True(d2.Ecart.MontantHT < 0);
        Assert.True(d2.Hausse);
        var d3 = c.Dalles.Single(d => d.DalleId == C);
        Assert.Null(d3.Ecart);
        Assert.False(d3.Hausse);

        // Total des deux dalles comparables : ratio pondéré par la surface, prix moyen au m².
        Assert.Equal(devis.TotalHT, c.TotalDevis!.MontantHT);
        Assert.Equal((150m, Math.Round((4 * 100m + 3 * 50m) / 150, 2)), (c.TotalDevis.Surface, c.TotalDevis.RatioActif));
        Assert.True(c.Hausse);

        // Relevés : montant, torons et surface de D2 et du total ; rien sur D1 ni D3.
        var ecarts = ComparaisonExecution.Ecarts(c);
        Assert.Equal(3, ecarts.Count(e => e.DalleId == B));
        Assert.Equal(3, ecarts.Count(e => e.DalleId == Guid.Empty));
        Assert.DoesNotContain(ecarts, e => e.DalleId == A || e.DalleId == C);
        Assert.All(ecarts, e => Assert.Equal(SourcesExecution.PreExecution, e.Source));
        Assert.True(ecarts.Single(e => e.DalleId == Guid.Empty && e.Nature == NaturesEcart.Prix).Hausse);
    }

    [Fact]
    public void Les_torons_de_la_pre_execution_suivent_la_case_doubler_les_ancrages()
    {
        var devis = DevisValide();
        var pre = Pre(devis, new DalleResume(A, "D1", "RDC", 100), new DalleResume(B, "D2", "R+1", 50));
        // D1 double ses ancrages : 10 ancrages S4 = 5 tendons de 4 torons, au devis comme en pré-exécution.
        var c = ComparaisonExecution.Comparer(devis, pre, [new DalleResume(A, "D1", "RDC", 100, DoublerAncrages: true), new DalleResume(B, "D2", "R+1", 50)]);
        var d1 = c.Dalles.Single(d => d.DalleId == A);
        Assert.Equal((20, 20), (d1.Devis!.Torons, d1.PreExecution!.Torons));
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
