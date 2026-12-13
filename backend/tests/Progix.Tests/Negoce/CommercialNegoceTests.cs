using Microsoft.Extensions.Logging.Abstractions;
using Progix.Modules.Negoce.Application;
using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Negoce;

/// <summary>Lot 3 de l'activité commerciale : retour impayé en vente directe et calculs lus par le module Commercial.</summary>
public class CommercialNegoceTests
{
    private static readonly DateOnly Jour = new(2026, 12, 13);

    private static PaiementClient Paiement(string mode = ModesPaiementNegoce.Cheque, decimal montant = 1200) =>
        new() { Mode = mode, Montant = montant, DatePaiement = Jour.AddDays(-10), Entite = Entites.Bbr };

    // ----- retour impayé (mêmes règles qu'en post-tension, 2026-12-02)

    [Fact]
    public void Un_cheque_ou_un_effet_se_retourne_impaye_avec_date_et_motif()
    {
        Assert.Null(RetourImpayeVente.Refus(Paiement(), Jour, "Provision insuffisante", Jour));
        Assert.Null(RetourImpayeVente.Refus(Paiement(ModesPaiementNegoce.Effet), Jour.AddDays(-10), "Provision insuffisante", Jour));
    }

    [Theory]
    [InlineData(ModesPaiementNegoce.Virement)]
    [InlineData(ModesPaiementNegoce.Especes)]
    public void Un_virement_ou_des_especes_ne_se_retournent_pas(string mode) =>
        Assert.Equal("Seul un chèque ou un effet reçu du client peut être retourné impayé.", RetourImpayeVente.Refus(Paiement(mode), Jour, "x", Jour));

    [Fact]
    public void La_date_du_retour_est_obligatoire_et_comprise_entre_le_paiement_et_aujourd_hui()
    {
        Assert.Equal("La date du retour par la banque est obligatoire.", RetourImpayeVente.Refus(Paiement(), null, "x", Jour));
        Assert.NotNull(RetourImpayeVente.Refus(Paiement(), Jour.AddDays(-11), "x", Jour));
        Assert.NotNull(RetourImpayeVente.Refus(Paiement(), Jour.AddDays(1), "x", Jour));
    }

    [Fact]
    public void Le_motif_du_retour_est_obligatoire() =>
        Assert.StartsWith("Le motif du retour est obligatoire", RetourImpayeVente.Refus(Paiement(), Jour, "  ", Jour));

    [Fact]
    public void Un_paiement_annule_ou_deja_retourne_ne_se_retourne_plus()
    {
        var p = Paiement();
        RetourImpayeVente.Appliquer(p, Jour, "Provision insuffisante", "comptable");
        Assert.Equal("Ce paiement est déjà marqué retourné impayé.", RetourImpayeVente.Refus(p, Jour, "x", Jour));
        Assert.Equal("Ce paiement est annulé.", RetourImpayeVente.Refus(new PaiementClient { Mode = ModesPaiementNegoce.Cheque, Annule = true, DatePaiement = Jour }, Jour, "x", Jour));
    }

    [Fact]
    public void Le_retour_annule_le_paiement_et_le_trace()
    {
        var p = Paiement();
        RetourImpayeVente.Appliquer(p, Jour, " Provision insuffisante ", "comptable");
        Assert.True(p.Annule);
        Assert.True(p.RetourneImpaye);
        Assert.Equal(Jour, p.RetourneLe);
        Assert.Equal("Chèque retourné impayé le 13/12/2026 : Provision insuffisante", p.MotifAnnulation);
        Assert.Equal("comptable", p.AnnulePar);
    }

    [Fact]
    public void Un_paiement_retourne_ne_compte_plus_dans_l_encaisse_et_la_facture_redevient_due()
    {
        var facture = Facture(Commande(10, 100), 10);
        var p = new PaiementClient { Mode = ModesPaiementNegoce.Cheque, Montant = facture.TotalTTC, DatePaiement = Jour };
        facture.Paiements.Add(p);
        Assert.Equal(0, VentesSupport.ResteAPayer(facture, []));
        RetourImpayeVente.Appliquer(p, Jour, "Provision insuffisante", "comptable");
        Assert.Equal(facture.TotalTTC, VentesSupport.ResteAPayer(facture, []));
    }

    // ----- régularisation constatée (décision D15)

    [Fact]
    public void Un_retour_est_regularise_quand_la_facture_est_soldee_depuis()
    {
        var facture = Facture(Commande(10, 100), 10);
        var retourne = new PaiementClient { Mode = ModesPaiementNegoce.Cheque, Montant = facture.TotalTTC, DatePaiement = Jour };
        facture.Paiements.Add(retourne);
        RetourImpayeVente.Appliquer(retourne, Jour, "Provision insuffisante", "comptable");
        Assert.False(CalculsVentes.Regularise(facture, []));

        facture.Paiements.Add(new PaiementClient { Mode = ModesPaiementNegoce.Virement, Montant = facture.TotalTTC - 1, DatePaiement = Jour });
        Assert.False(CalculsVentes.Regularise(facture, []));
        facture.Paiements.Add(new PaiementClient { Mode = ModesPaiementNegoce.Virement, Montant = 1, DatePaiement = Jour });
        Assert.True(CalculsVentes.Regularise(facture, []));
    }

    [Fact]
    public void Un_avoir_total_solde_aussi_la_facture()
    {
        var facture = Facture(Commande(10, 100), 10);
        var avoir = new DocumentVente { Type = TypesVente.Avoir, Etat = EtatsVente.Emis, TauxTva = facture.TauxTva, Lignes = [new LigneVente { Quantite = 10, PrixUnitaire = 100 }] };
        Assert.True(CalculsVentes.Regularise(facture, [avoir]));
    }

    // ----- carnet des commandes de vente

    [Fact]
    public void Livre_et_facture_d_une_commande_en_HT_net_d_avoirs()
    {
        var commande = Commande(10, 100);
        var bl1 = Bon(commande, 4, new DateOnly(2026, 12, 1), "BL-1");
        var bl2 = Bon(commande, 3, new DateOnly(2026, 12, 5), "BL-2");
        var facture = Facture(commande, 4);
        var avoir = new DocumentVente { Type = TypesVente.Avoir, Etat = EtatsVente.Emis, ParentId = facture.Id, Lignes = [new LigneVente { Quantite = 1, PrixUnitaire = 100 }] };
        var enfants = new[] { bl1, bl2, facture };
        Assert.Equal(700, CalculsVentes.LivreHT(commande, enfants));
        Assert.Equal(300, CalculsVentes.FactureHT(enfants, [avoir]));
        Assert.False(CalculsVentes.EntierementLivree(commande, enfants));
        Assert.True(CalculsVentes.EntierementLivree(commande, [.. enfants, Bon(commande, 3, Jour, "BL-3")]));
    }

    [Fact]
    public void Un_bon_annule_ne_livre_rien()
    {
        var commande = Commande(10, 100);
        var bl = Bon(commande, 10, Jour, "BL-1");
        bl.Etat = EtatsVente.Annule;
        Assert.False(CalculsVentes.EntierementLivree(commande, [bl]));
        Assert.Empty(CalculsVentes.BonsNonFactures(commande, [bl]));
    }

    [Fact]
    public void Une_commande_annulee_n_est_jamais_entierement_livree()
    {
        var commande = Commande(1, 100);
        commande.Etat = EtatsVente.Annule;
        Assert.False(CalculsVentes.EntierementLivree(commande, []));
    }

    [Fact]
    public void Les_quantites_facturees_s_imputent_aux_bons_les_plus_anciens()
    {
        var commande = Commande(10, 100);
        var bl1 = Bon(commande, 4, new DateOnly(2026, 12, 1), "BL-1");
        var bl2 = Bon(commande, 3, new DateOnly(2026, 12, 5), "BL-2");
        var facture = Facture(commande, 5);
        var ouverts = CalculsVentes.BonsNonFactures(commande, [bl2, bl1, facture]);
        // BL-1 est entièrement facturé (4), BL-2 l'est pour 1 : il reste 2 × 100 HT, soit 240 TTC.
        var seul = Assert.Single(ouverts);
        Assert.Equal(bl2.Id, seul.Bon.Id);
        Assert.Equal(200, seul.HT);
        Assert.Equal(240, seul.TTC);
    }

    // ----- avancement des affaires (ISuiviAffaires)

    [Fact]
    public async Task Une_panne_du_suivi_des_affaires_n_interrompt_pas_l_action()
    {
        var temoin = new SuiviTemoin();
        var suivi = new SuiviVentes([new SuiviEnPanne(), temoin], NullLogger<SuiviVentes>.Instance);
        await suivi.CommandeAsync(new DocumentVente { Type = TypesVente.Commande }, EvenementsPiece.CommandeCreee);
        Assert.Single(temoin.Recus);
    }

    [Fact]
    public async Task Une_commande_sans_devis_est_signalee_sans_cible_et_une_commande_de_devis_avec_son_devis()
    {
        var temoin = new SuiviTemoin();
        var suivi = new SuiviVentes([temoin], NullLogger<SuiviVentes>.Instance);
        var sansDevis = new DocumentVente { Type = TypesVente.Commande };
        var devisId = Guid.NewGuid();
        var issue = new DocumentVente { Type = TypesVente.Commande, ParentId = devisId };
        await suivi.CommandeAsync(sansDevis, EvenementsPiece.CommandeCreee);
        await suivi.CommandeAsync(issue, EvenementsPiece.Annule);
        await suivi.DevisAsync(new DocumentVente { Type = TypesVente.Devis }, EvenementsPiece.Signe);

        Assert.Equal(new EvenementPiece(SourcesPieces.Negoce, TypesPiece.CommandeVente, null, sansDevis.Id, EvenementsPiece.CommandeCreee), temoin.Recus[0]);
        Assert.Equal(new EvenementPiece(SourcesPieces.Negoce, TypesPiece.CommandeVente, devisId, issue.Id, EvenementsPiece.Annule), temoin.Recus[1]);
        Assert.Equal(TypesPiece.DevisVente, temoin.Recus[2].Type);
        Assert.Equal(temoin.Recus[2].PieceId, temoin.Recus[2].CibleId);
    }

    // ----- aides

    private static DocumentVente Commande(decimal quantite, decimal prix) => new()
    {
        Type = TypesVente.Commande, Etat = EtatsVente.Ouvert, Entite = Entites.Bbr, TauxTva = 20, DateDocument = Jour,
        Lignes = [new LigneVente { Quantite = quantite, PrixUnitaire = prix }],
    };

    private static DocumentVente Bon(DocumentVente commande, decimal quantite, DateOnly date, string numero) => new()
    {
        Type = TypesVente.Livraison, Etat = EtatsVente.Emis, ParentId = commande.Id, DateDocument = date, Numero = numero, TauxTva = commande.TauxTva,
        Lignes = [new LigneVente { Quantite = quantite, PrixUnitaire = commande.Lignes[0].PrixUnitaire, SourceLigneId = commande.Lignes[0].Id }],
    };

    private static DocumentVente Facture(DocumentVente commande, decimal quantite) => new()
    {
        Type = TypesVente.Facture, Etat = EtatsVente.Emis, ParentId = commande.Id, DateDocument = Jour, TauxTva = commande.TauxTva,
        Lignes = [new LigneVente { Quantite = quantite, PrixUnitaire = commande.Lignes[0].PrixUnitaire, SourceLigneId = commande.Lignes[0].Id }],
    };

    private sealed class SuiviEnPanne : ISuiviAffaires
    {
        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default) => throw new InvalidOperationException("Base commerciale injoignable.");
    }

    private sealed class SuiviTemoin : ISuiviAffaires
    {
        public List<EvenementPiece> Recus { get; } = [];

        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default) { Recus.Add(evenement); return Task.CompletedTask; }
    }
}
