using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Negoce;

/// <summary>Lot 2 BECOMAR, étape 2 : la livraison de BECOMAR à AFRICA PT entre dans le stock d'AFRICA PT.</summary>
public class CessionTests
{
    [Fact]
    public void Seule_BECOMAR_vendant_a_la_fiche_AFRICA_PT_est_une_cession()
    {
        Assert.True(Cession.Est(Entites.Bbr, Entites.Apt));
        Assert.False(Cession.Est(Entites.Bbr, null));
        Assert.False(Cession.Est(Entites.Apt, Entites.Apt));
    }

    [Fact]
    public void Une_societe_ne_se_vend_pas_a_elle_meme_et_le_sens_inverse_n_est_pas_prevu()
    {
        Assert.Null(Cession.RefusClient(Entites.Apt, null, "Client"));
        Assert.Null(Cession.RefusClient(Entites.Bbr, Entites.Apt, "AFRICA PT"));
        Assert.Contains("elle-même", Cession.RefusClient(Entites.Apt, Entites.Apt, "AFRICA PT"));
        Assert.Contains("n'est pas prévue", Cession.RefusClient(Entites.Apt, Entites.Bbr, "BECOMAR"));
    }

    private static (DocumentVente Commande, CommandeAchat Achat) Commande()
    {
        var commande = new DocumentVente { Type = TypesVente.Commande, Numero = "CMD-00001-2026", Entite = Entites.Bbr };
        commande.Lignes.Add(new LigneVente { Designation = "Hourdis 16", Quantite = 1000, PrixUnitaire = 6.5m, Unite = "u" });
        commande.Lignes.Add(new LigneVente { Designation = "Poutrelle", Quantite = 50, PrixUnitaire = 40m, Unite = "ml" });
        var achat = new CommandeAchat { Numero = "ACH-00001-2026", Entite = Entites.Apt, Lignes = Cession.LignesAchat(commande) };
        return (commande, achat);
    }

    [Fact]
    public void La_commande_d_achat_reprend_les_lignes_au_prix_de_cession()
    {
        var (commande, achat) = Commande();
        Assert.Equal(commande.Lignes.Select(l => (l.Id, l.Quantite, l.PrixUnitaire)), achat.Lignes.Select(l => (l.CessionLigneId!.Value, l.Quantite, l.PrixUnitaire)));
        Assert.Equal(commande.TotalHT, achat.TotalHT);
    }

    [Fact]
    public void Chaque_livraison_est_recue_sur_la_ligne_correspondante_sans_depasser_la_commande()
    {
        var (commande, achat) = Commande();
        var bl = new DocumentVente { Type = TypesVente.Livraison };
        bl.Lignes.Add(new LigneVente { Designation = "Hourdis 16", Quantite = 400, SourceLigneId = commande.Lignes[0].Id });
        var (recues, refus) = Cession.Recues(achat, bl);
        Assert.Null(refus);
        Assert.Equal(400, recues!.Single(r => r.Ligne.CessionLigneId == commande.Lignes[0].Id).Quantite);

        achat.Lignes[0].QuantiteRecue = 900;
        Assert.NotNull(Cession.Recues(achat, bl).Refus);

        var etrangere = new DocumentVente { Type = TypesVente.Livraison };
        etrangere.Lignes.Add(new LigneVente { Designation = "Agglos", Quantite = 1, SourceLigneId = Guid.NewGuid() });
        Assert.Contains("n'a pas de ligne", Cession.Recues(achat, etrangere).Refus);
    }
}

/// <summary>Lot 2 BECOMAR, étape 3 : la facture de cession et sa facture fournisseur.</summary>
public class FactureCessionTests
{
    private static (CommandeAchat Achat, FactureFournisseur Reflet) Achat(decimal paye, params decimal[] autres)
    {
        var achat = new CommandeAchat { Numero = "ACH-00001-2026", Entite = Entites.Apt };
        var reflet = new FactureFournisseur { NumeroFournisseur = "FAC-00002-2026", MontantTTC = 120, CessionFactureId = Guid.NewGuid() };
        achat.Factures.Add(reflet);
        foreach (var m in autres) achat.Factures.Add(new FactureFournisseur { MontantTTC = m });
        if (paye > 0) achat.Paiements.Add(new PaiementFournisseur { Montant = paye });
        return (achat, reflet);
    }

    [Fact]
    public void Sans_paiement_la_facture_de_cession_s_annule()
    {
        var (achat, reflet) = Achat(0);
        Assert.Null(Cession.RefusAnnulationFacture(achat, reflet));
    }

    [Fact]
    public void Un_paiement_couvert_par_les_autres_factures_ne_bloque_pas()
    {
        var (achat, reflet) = Achat(100, 150);
        Assert.Null(Cession.RefusAnnulationFacture(achat, reflet));
    }

    [Fact]
    public void Un_paiement_qui_couvre_cette_facture_bloque_l_annulation()
    {
        var (achat, reflet) = Achat(100);
        Assert.Contains("annulez d'abord ce paiement", Cession.RefusAnnulationFacture(achat, reflet));
        achat.Paiements[0].Annule = true;
        Assert.Null(Cession.RefusAnnulationFacture(achat, reflet));
    }
}
