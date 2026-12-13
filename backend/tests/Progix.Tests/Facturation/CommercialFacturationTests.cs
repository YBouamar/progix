using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Facturation;

/// <summary>
/// Lectures de l'activité commerciale dans la facturation (lot 2) : CA net HT avec avoir à sa date, restes dus et effets en portefeuille,
/// retours impayés régularisés constatés, valorisation des bons, cessions exclues.
/// </summary>
public class CommercialFacturationTests
{
    private static readonly DateOnly Jour = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly Janvier = new(2026, 1, 15), Mars = new(2026, 3, 10);
    private static readonly Guid Client = Guid.NewGuid(), Groupe = Guid.NewGuid(), Projet = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid();
    private static readonly IReadOnlySet<Guid> AucunExclu = new HashSet<Guid>();
    private static readonly Dictionary<Guid, string> Activites = new() { [Projet] = "post_tension" };

    // Facture de livraison : une ligne par dalle, TTC = net HT × 1,2.
    private static Facture Livraison(DateOnly date, decimal acompteDeduit = 0, Guid? client = null, string entite = Entites.Bbr, params (Guid Dalle, decimal HT)[] lignes)
    {
        var f = new Facture
        {
            Id = Guid.NewGuid(), Numero = $"FAC-{Guid.NewGuid():N}"[..12], Entite = entite, ProjetId = Projet, ClientId = client ?? Client, DateFacture = date,
            Echeance = date.AddDays(30), TauxTva = 20, Type = TypesFacture.Livraison,
            Lignes = lignes.Select((l, i) => new LigneFacture { Ordre = i, DalleId = l.Dalle, MontantHT = l.HT, Libelle = $"D{i} · niveau" }).ToList(),
        };
        f.TotalHT = lignes.Sum(l => l.HT);
        f.AcompteDeduit = acompteDeduit;
        f.NetHT = f.TotalHT - acompteDeduit;
        f.TotalTTC = f.NetHT * 1.2m;
        f.Parts = Imputation.PartsLivraison(f);
        return f;
    }

    private static Avoir Avoir(Facture f, DateOnly date, decimal ht, bool total = false, bool annule = false)
    {
        var a = new Avoir { Id = Guid.NewGuid(), Numero = $"AV-{Guid.NewGuid():N}"[..11], Entite = f.Entite, FactureId = f.Id, DateAvoir = date, MontantHT = ht, TotalTTC = ht * 1.2m, Total = total, Annule = annule };
        f.Avoirs.Add(a);
        return a;
    }

    private static Encaissement Paiement(decimal montant, Guid dalle, string mode = ModesPaiement.Virement, DateOnly? date = null, DateOnly? echeanceEffet = null) => new()
    {
        Id = Guid.NewGuid(), ProjetId = Projet, ClientId = Client, Montant = montant, Mode = mode, DatePaiement = date ?? Jour.AddDays(-20), EcheanceEffet = echeanceEffet,
        Dalles = [new PaiementDalle { DalleId = dalle, Montant = montant }],
    };

    private static Encaissement Retourne(Encaissement e, DateOnly le)
    {
        e.Annule = true; e.RetourneImpaye = true; e.RetourneLe = le;
        e.MotifAnnulation = $"Chèque retourné impayé le {le:dd/MM/yyyy} : provision insuffisante";
        return e;
    }

    // ----- chiffre d'affaires

    [Fact]
    public void Le_CA_compte_le_net_HT_et_l_ancienne_facture_d_acompte_une_seule_fois()
    {
        // Ancienne facture d'acompte de 300 HT, puis facture de livraison de 1 000 HT dont 300 d'acompte déduit.
        var acompte = new Facture { Id = Guid.NewGuid(), Numero = "FAC-ACOMPTE", Entite = Entites.Bbr, ProjetId = Projet, ClientId = Client, Type = TypesFacture.Acompte,
            DateFacture = Janvier, TotalHT = 300, NetHT = 300, TotalTTC = 360 };
        var livraison = Livraison(Mars, 300, null, Entites.Bbr, (A, 1000));
        var lignes = CalculChiffreAffaires.Lignes([acompte, livraison], new(2026, 1, 1), new(2026, 12, 31), null, AucunExclu, Activites);
        Assert.Equal(1000m, lignes.Sum(l => l.MontantHT));
        Assert.Equal(700m, lignes.Single(l => l.PieceId == livraison.Id).MontantHT);
        Assert.All(lignes, l => Assert.Equal(SourcesPieces.Projets, l.Source));
    }

    [Fact]
    public void L_avoir_compte_a_sa_propre_date_en_negatif()
    {
        var f = Livraison(Janvier, 0, null, Entites.Bbr, (A, 1000));
        var a = Avoir(f, Mars, 200);
        var janvier = CalculChiffreAffaires.Lignes([f], new(2026, 1, 1), new(2026, 1, 31), null, AucunExclu, Activites);
        var mars = CalculChiffreAffaires.Lignes([f], new(2026, 3, 1), new(2026, 3, 31), null, AucunExclu, Activites);
        Assert.Equal(1000m, janvier.Single().MontantHT);
        var ligne = mars.Single();
        Assert.Equal((TypesPiece.Avoir, a.Id, -200m, -240m, Mars), (ligne.Type, ligne.PieceId, ligne.MontantHT, ligne.MontantTTC, ligne.Date));
        Assert.Equal(f.ClientId, ligne.ClientId);
    }

    [Fact]
    public void Un_avoir_total_compense_la_facture_a_sa_date_et_un_avoir_annule_ne_compte_pas()
    {
        var f = Livraison(Janvier, 0, null, Entites.Bbr, (A, 1000));
        Avoir(f, Janvier.AddDays(2), 100, annule: true);
        Avoir(f, Mars, 1000, total: true);
        var annee = CalculChiffreAffaires.Lignes([f], new(2026, 1, 1), new(2026, 12, 31), null, AucunExclu, Activites);
        Assert.Equal(0m, annee.Sum(l => l.MontantHT));
        Assert.Equal(2, annee.Count);
        Assert.Equal(1000m, CalculChiffreAffaires.Lignes([f], new(2026, 1, 1), new(2026, 2, 28), null, AucunExclu, Activites).Sum(l => l.MontantHT));
    }

    [Fact]
    public void Le_CA_filtre_la_societe_exclut_les_cessions_et_porte_l_activite()
    {
        var bbr = Livraison(Janvier, 0, null, Entites.Bbr, (A, 1000));
        var apt = Livraison(Janvier, 0, null, Entites.Apt, (B, 500));
        var cession = Livraison(Janvier, 0, Groupe, Entites.Bbr, (B, 800));
        var lignes = CalculChiffreAffaires.Lignes([bbr, apt, cession], new(2026, 1, 1), new(2026, 1, 31), Entites.Bbr, new HashSet<Guid> { Groupe },
            new Dictionary<Guid, string> { [Projet] = "dalles_alveolees" });
        var l = Assert.Single(lignes);
        Assert.Equal(bbr.Id, l.PieceId);
        Assert.Equal("dalles_alveolees", l.Activite);
        Assert.Null(l.CommandeVenteId);
        // Projet introuvable : activité de la post-tension par défaut.
        Assert.Equal(CalculChiffreAffaires.ActiviteParDefaut, CalculChiffreAffaires.Lignes([apt], new(2026, 1, 1), new(2026, 1, 31), null, AucunExclu, new Dictionary<Guid, string>()).Single().Activite);
    }

    // ----- créances

    [Fact]
    public void Le_reste_d_une_facture_est_celui_de_l_imputation_avec_les_effets_en_portefeuille_dedans()
    {
        var f = Livraison(Jour.AddDays(-30), 0, null, Entites.Bbr, (A, 1000)); // 1 200 TTC
        Avoir(f, Jour.AddDays(-10), 100); // 120 TTC
        var encaissements = new[] { Paiement(300, A), Paiement(400, A, ModesPaiement.Effet, echeanceEffet: Jour.AddDays(20)) };
        Imputation.Imputer([f], encaissements, Jour);
        var piece = Assert.Single(CalculCreances.FacturesOuvertes([f], AucunExclu));
        Assert.Equal(1200m - 120m - 300m, piece.ResteTTC);
        Assert.Equal(f.Reste, piece.ResteTTC);
        Assert.Equal(400m, piece.EffetsEnPortefeuille);
        Assert.Equal((TypesPiece.Facture, f.Echeance, f.DateFacture), (piece.Type, piece.Echeance, piece.Date));
    }

    [Fact]
    public void Trop_percu_facture_soldee_ou_annulee_et_cession_n_apparaissent_pas()
    {
        var tropPercu = Livraison(Jour.AddDays(-30), 0, null, Entites.Bbr, (A, 1000));
        Avoir(tropPercu, Jour.AddDays(-5), 500);
        var annulee = Livraison(Jour.AddDays(-30), 0, null, Entites.Bbr, (B, 1000));
        Avoir(annulee, Jour.AddDays(-5), 1000, total: true);
        var cession = Livraison(Jour.AddDays(-30), 0, Groupe, Entites.Bbr, (Guid.NewGuid(), 1000));
        // Ancien règlement non ventilé, rattaché à sa facture : il peut dépasser le dû (trop-perçu).
        var ancien = new Encaissement { FactureId = tropPercu.Id, Montant = 1200, Mode = ModesPaiement.Virement, DatePaiement = Jour.AddDays(-20) };
        Imputation.Imputer([tropPercu, annulee, cession], [ancien], Jour);
        Assert.True(tropPercu.Reste < 0);
        Assert.Empty(CalculCreances.FacturesOuvertes([tropPercu, annulee, cession], new HashSet<Guid> { Groupe }));
    }

    [Fact]
    public void Un_cheque_retourne_n_est_pas_regularise_tant_que_la_facture_n_est_pas_soldee()
    {
        var f = Livraison(Jour.AddDays(-40), 0, null, Entites.Bbr, (A, 1000)); // 1 200 TTC
        var cheque = Retourne(Paiement(1200, A, ModesPaiement.Cheque, Jour.AddDays(-30)), Jour.AddDays(-25));
        var encaissements = new List<Encaissement> { cheque };
        Imputation.Imputer([f], encaissements, Jour);
        Assert.False(CalculCreances.Regularise(cheque, [f], encaissements, Jour));

        // Un effet non échu ne solde pas encore la facture.
        encaissements.Add(Paiement(1200, A, ModesPaiement.Effet, Jour.AddDays(-2), Jour.AddDays(30)));
        Imputation.Imputer([f], encaissements, Jour);
        Assert.False(CalculCreances.Regularise(cheque, [f], encaissements, Jour));

        // Un virement solde la facture : le retour est régularisé, constaté.
        encaissements[1] = Paiement(1200, A, ModesPaiement.Virement, Jour.AddDays(-2));
        Imputation.Imputer([f], encaissements, Jour);
        Assert.True(CalculCreances.Regularise(cheque, [f], encaissements, Jour));
    }

    [Fact]
    public void Un_paiement_d_avance_retourne_est_regularise_par_un_reglement_recu_depuis_le_retour()
    {
        var cheque = Retourne(Paiement(500, A, ModesPaiement.Cheque, Jour.AddDays(-30)), Jour.AddDays(-20));
        var avant = Paiement(500, A, ModesPaiement.Virement, Jour.AddDays(-25)); // antérieur au retour : ne remplace pas le chèque
        Assert.False(CalculCreances.Regularise(cheque, [], [cheque, avant], Jour));
        var partiel = Paiement(200, A, ModesPaiement.Virement, Jour.AddDays(-5));
        Assert.False(CalculCreances.Regularise(cheque, [], [cheque, avant, partiel], Jour));
        var complement = Paiement(300, A, ModesPaiement.Especes, Jour.AddDays(-1));
        Assert.True(CalculCreances.Regularise(cheque, [], [cheque, avant, partiel, complement], Jour));
    }

    [Fact]
    public void Le_motif_du_retour_se_lit_sans_le_prefixe_de_l_enregistrement()
    {
        Assert.Equal("provision insuffisante", CalculCreances.Motif("Chèque retourné impayé le 02/12/2026 : provision insuffisante"));
        Assert.Equal("Saisie en double", CalculCreances.Motif("Saisie en double"));
        Assert.Null(CalculCreances.Motif(null));
    }

    // ----- bons et carnet

    private static readonly DevisValide Devis = new(Guid.NewGuid(), "DEV-00001-2026", 1, DateTime.UtcNow, 0, new Dictionary<Guid, decimal> { [A] = 400m, [B] = 1500m },
        Quantites: new Dictionary<Guid, QuantiteDevis> { [B] = new("forfait", 1) });

    private static BonLivraison Bon(Guid? factureId, params (Guid Dalle, decimal Surface)[] lignes) => new()
    {
        Id = Guid.NewGuid(), Numero = "BL-00001-2026", Entite = Entites.Bbr, ProjetId = Projet, FactureId = factureId, DateLivraison = Jour.AddDays(-3),
        Lignes = lignes.Select((l, i) => new LigneLivraison { DalleId = l.Dalle, Ordre = i, Surface = l.Surface }).ToList(),
    };

    [Fact]
    public void Un_bon_se_valorise_au_prix_du_devis_et_a_la_quantite_hors_m2()
    {
        var acomptes = new Dictionary<Guid, decimal> { [Devis.Id] = 30 };
        Assert.Equal((2000m, 600m), ValorisationBons.Ligne(new LigneLivraison { DalleId = A, Surface = 5 }, [Devis], acomptes));
        Assert.Equal((1500m, 450m), ValorisationBons.Ligne(new LigneLivraison { DalleId = B, Surface = 80 }, [Devis], acomptes));
        Assert.Null(ValorisationBons.Ligne(new LigneLivraison { DalleId = Guid.NewGuid(), Surface = 5 }, [Devis], acomptes));
        // Bon non facturé : net de l'acompte, TVA à 20 % ou client exonéré.
        var bon = Bon(null, (A, 5));
        Assert.Equal(1680m, ValorisationBons.NonFactureTtc(bon, [Devis], acomptes, exonere: false));
        Assert.Equal(1400m, ValorisationBons.NonFactureTtc(bon, [Devis], acomptes, exonere: true));
    }

    [Fact]
    public void Le_pourcentage_d_acompte_ignore_les_acomptes_annules_et_reste_plafonne()
    {
        var a1 = new Facture { Type = TypesFacture.Acompte, DevisId = Devis.Id, AcomptePct = 70 };
        var a2 = new Facture { Type = TypesFacture.Acompte, DevisId = Devis.Id, AcomptePct = 50 };
        var annule = new Facture { Id = Guid.NewGuid(), Type = TypesFacture.Acompte, DevisId = Devis.Id, AcomptePct = 30 };
        Avoir(annule, Jour, 0, total: true);
        Assert.Equal(100m, ValorisationBons.Acomptes([a1, a2, annule])[Devis.Id]);
        Assert.Equal(70m, ValorisationBons.Acomptes([a1, annule])[Devis.Id]);
    }

    [Fact]
    public void Le_carnet_d_un_projet_additionne_livre_facture_et_non_facture()
    {
        var f = Livraison(Jour.AddDays(-2), 0, null, Entites.Bbr, (A, 2000));
        Avoir(f, Jour.AddDays(-1), 200);
        Avoir(f, Jour.AddDays(-1), 50, annule: true);
        var facture = Bon(f.Id, (A, 5));
        var aFacturer = Bon(null, (B, 80));
        var l = ValorisationBons.Livraisons(Projet, Entites.Bbr, [facture, aFacturer], [f], [Devis], exonere: false);
        Assert.Equal(3500m, l.LivreHT);     // 400 × 5 + forfait 1 500
        Assert.Equal(1800m, l.FactureHT);   // 2 000 moins l'avoir de 200, l'avoir annulé ne compte pas
        Assert.Equal(1800m, l.NonFactureTTC); // 1 500 HT × 1,2
        Assert.Equal(new[] { A, B }.OrderBy(x => x), l.DallesLivrees.OrderBy(x => x));
        Assert.Equal(Entites.Bbr, l.Entite);
    }

    [Fact]
    public void Une_facture_annulee_par_avoir_total_sort_du_facture_et_son_bon_redevient_non_facture()
    {
        var f = Livraison(Jour.AddDays(-2), 0, null, Entites.Bbr, (A, 2000));
        Avoir(f, Jour.AddDays(-1), 2000, total: true);
        var l = ValorisationBons.Livraisons(Projet, Entites.Bbr, [Bon(null, (A, 5))], [f], [Devis], exonere: false);
        Assert.Equal(0m, l.FactureHT);
        Assert.Equal(2400m, l.NonFactureTTC);
        Assert.Equal(2000m, l.LivreHT);
    }
}
