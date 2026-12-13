using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>Crédit client (lot 7) : circuit d'ouverture de compte par société et circuit de demande de plafond (décisions D3, D5, D13).</summary>
public class CreditTests
{
    private static readonly DateTime T0 = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Demandeur = Guid.NewGuid(), Manager = Guid.NewGuid(), Ressources = Guid.NewGuid(), Compta = Guid.NewGuid(), Dc = Guid.NewGuid(), Dg = Guid.NewGuid();

    private static OuvertureCompte NouvelleOuverture()
    {
        var o = new OuvertureCompte { FicheId = Guid.NewGuid(), Entite = Entites.Bbr };
        CircuitOuverture.Demarrer(o, Demandeur, "Technico", "Premier contact", T0);
        return o;
    }

    private static DemandePlafond NouveauPlafond(bool avisDOffice = false)
    {
        var d = new DemandePlafond { FicheId = Guid.NewGuid(), Entite = Entites.Bbr, MontantDemande = 500_000m };
        CircuitPlafond.Demarrer(d, avisDOffice, avisDOffice ? Dc : Demandeur, T0);
        return d;
    }

    // ---------- Ouverture de compte

    [Fact]
    public void Chaque_etape_a_sa_fonctionnalite_et_son_suivant()
    {
        Assert.Equal(Droits.ComOuvertureValidation, CircuitOuverture.Fonctionnalite(EtapesOuverture.ValidationManager));
        Assert.Equal(Droits.ComOuvertureRevue, CircuitOuverture.Fonctionnalite(EtapesOuverture.RevueRessources));
        Assert.Equal(Droits.ComOuvertureSaisie, CircuitOuverture.Fonctionnalite(EtapesOuverture.SaisieComptabilite));
        Assert.Null(CircuitOuverture.Fonctionnalite(EtapesOuverture.Terminee));
        Assert.Equal(EtapesOuverture.RevueRessources, CircuitOuverture.Suivante(EtapesOuverture.ValidationManager));
        Assert.Equal(EtapesOuverture.SaisieComptabilite, CircuitOuverture.Suivante(EtapesOuverture.RevueRessources));
        Assert.Equal(EtapesOuverture.Terminee, CircuitOuverture.Suivante(EtapesOuverture.SaisieComptabilite));
    }

    [Fact]
    public void La_demande_part_a_la_validation_du_manager()
    {
        var o = NouvelleOuverture();
        Assert.Equal(EtapesOuverture.ValidationManager, o.Etape);
        Assert.Equal(Demandeur, o.DemandeParId);
        Assert.Equal("Premier contact", o.Commentaire);
    }

    [Fact]
    public void Les_trois_etapes_menent_au_compte_ouvert_avec_un_code_en_majuscules()
    {
        var o = NouvelleOuverture();
        Assert.Null(CircuitOuverture.Valider(o, Manager, T0.AddHours(1)));
        Assert.Equal(EtapesOuverture.RevueRessources, o.Etape);
        Assert.Equal(Manager, o.ValidationParId);
        Assert.Null(CircuitOuverture.Valider(o, Ressources, T0.AddHours(2)));
        Assert.Equal(EtapesOuverture.SaisieComptabilite, o.Etape);
        Assert.Equal(Ressources, o.RevueParId);

        // La validation simple ne termine pas : le code client est obligatoire à la dernière étape.
        Assert.NotNull(CircuitOuverture.Valider(o, Compta, T0.AddHours(3)));
        Assert.NotNull(CircuitOuverture.Terminer(o, Compta, "  ", T0.AddHours(3), out _));
        Assert.Equal(EtapesOuverture.SaisieComptabilite, o.Etape);
        Assert.Null(CircuitOuverture.Terminer(o, Compta, "  bbr-0042 ", T0.AddHours(3), out var code));
        Assert.Equal("BBR-0042", code);
        Assert.Equal(EtapesOuverture.Terminee, o.Etape);
        Assert.Equal(Compta, o.SaisieParId);
    }

    [Fact]
    public void Le_code_client_a_quarante_caracteres_au_plus()
    {
        var o = NouvelleOuverture();
        CircuitOuverture.Valider(o, Manager, T0);
        CircuitOuverture.Valider(o, Ressources, T0);
        Assert.NotNull(CircuitOuverture.Terminer(o, Compta, new string('x', 41), T0, out _));
        Assert.Null(CircuitOuverture.Terminer(o, Compta, new string('x', 40), T0, out var code));
        Assert.Equal(40, code.Length);
    }

    [Theory]
    [InlineData(EtapesOuverture.ValidationManager)]
    [InlineData(EtapesOuverture.RevueRessources)]
    [InlineData(EtapesOuverture.SaisieComptabilite)]
    public void Un_refus_exige_un_motif_a_chaque_etape_et_garde_la_trace(string etape)
    {
        var o = NouvelleOuverture();
        o.Etape = etape;
        Assert.Equal("Indiquez le motif du refus.", CircuitOuverture.Refuser(o, Manager, "  ", T0));
        Assert.Equal(etape, o.Etape);
        Assert.Null(CircuitOuverture.Refuser(o, Manager, "Dossier incomplet", T0.AddHours(1)));
        Assert.Equal(EtapesOuverture.Refusee, o.Etape);
        Assert.Equal("Dossier incomplet", o.Commentaire);
        Assert.False(CircuitOuverture.EnCours(o.Etape));
        Assert.NotNull(CircuitOuverture.Refuser(o, Manager, "Encore", T0));
    }

    [Fact]
    public void Une_demande_refusee_se_refait_depuis_le_debut_sans_les_traces_precedentes()
    {
        var o = NouvelleOuverture();
        CircuitOuverture.Valider(o, Manager, T0);
        CircuitOuverture.Refuser(o, Ressources, "RC illisible", T0);
        Assert.Null(CircuitOuverture.ErreurDemande(o, false, "BECOMAR"));

        var autre = Guid.NewGuid();
        CircuitOuverture.Demarrer(o, autre, "Autre", null, T0.AddDays(1));
        Assert.Equal(EtapesOuverture.ValidationManager, o.Etape);
        Assert.Equal(autre, o.DemandeParId);
        Assert.Null(o.ValidationParId);
        Assert.Null(o.RevueParId);
        Assert.Null(o.Commentaire);
    }

    [Fact]
    public void Une_seule_demande_en_cours_et_pas_de_demande_sur_un_compte_deja_ouvert()
    {
        var o = NouvelleOuverture();
        Assert.Equal("Une demande d'ouverture de compte est déjà en cours chez BECOMAR.", CircuitOuverture.ErreurDemande(o, false, "BECOMAR"));
        Assert.Equal("Le compte est déjà ouvert chez Africa PT / MK4.", CircuitOuverture.ErreurDemande(null, true, "Africa PT / MK4"));
        o.Etape = EtapesOuverture.Terminee;
        Assert.NotNull(CircuitOuverture.ErreurDemande(o, false, "BECOMAR"));
        Assert.Null(CircuitOuverture.ErreurDemande(null, false, "BECOMAR"));
    }

    // ---------- Demande de plafond

    [Fact]
    public void Une_demande_attend_l_avis_du_directeur_commercial()
    {
        var d = NouveauPlafond();
        Assert.Equal(StatutsPlafond.AttenteDirecteurCommercial, d.Statut);
        Assert.Null(d.AvisDC);
        Assert.True(CircuitPlafond.EnCours(d.Statut));
    }

    [Fact]
    public void La_demande_du_directeur_commercial_porte_son_avis_d_office()
    {
        var d = NouveauPlafond(avisDOffice: true);
        Assert.Equal(StatutsPlafond.AttenteDirection, d.Statut);
        Assert.True(d.AvisDCFavorable);
        Assert.Equal(Dc, d.AvisDCParId);
        Assert.Equal("Demande présentée par le directeur commercial.", d.AvisDC);
    }

    [Theory]
    [InlineData(DecisionsPlafond.Favorable, true)]
    [InlineData(DecisionsPlafond.Defavorable, false)]
    public void Un_avis_favorable_ou_defavorable_envoie_la_demande_a_la_direction(string decision, bool favorable)
    {
        var d = NouveauPlafond();
        Assert.Null(CircuitPlafond.DonnerAvis(d, Dc, decision, "  Client solvable  ", T0));
        Assert.Equal(StatutsPlafond.AttenteDirection, d.Statut);
        Assert.Equal(favorable, d.AvisDCFavorable);
        Assert.Equal("Client solvable", d.AvisDC);
        Assert.Null(d.DecisionParId);
    }

    [Fact]
    public void Le_refus_direct_clot_la_demande_sans_passer_a_la_direction()
    {
        var d = NouveauPlafond();
        Assert.Null(CircuitPlafond.DonnerAvis(d, Dc, DecisionsPlafond.Refuser, "Impayés en cours", T0));
        Assert.Equal(StatutsPlafond.Refusee, d.Statut);
        Assert.False(d.AvisDCFavorable);
        Assert.Equal(Dc, d.DecisionParId);
    }

    [Fact]
    public void L_avis_est_obligatoire_et_ne_se_donne_qu_une_fois()
    {
        var d = NouveauPlafond();
        Assert.Equal("Rédigez votre avis.", CircuitPlafond.DonnerAvis(d, Dc, DecisionsPlafond.Favorable, " ", T0));
        Assert.NotNull(CircuitPlafond.DonnerAvis(d, Dc, "peut-etre", "Avis", T0));
        Assert.Equal(StatutsPlafond.AttenteDirecteurCommercial, d.Statut);
        Assert.Null(CircuitPlafond.DonnerAvis(d, Dc, DecisionsPlafond.Favorable, "Avis", T0));
        Assert.NotNull(CircuitPlafond.DonnerAvis(d, Dc, DecisionsPlafond.Favorable, "Avis", T0));
    }

    [Fact]
    public void La_direction_accorde_un_montant_ou_refuse_et_ne_decide_qu_apres_l_avis()
    {
        var d = NouveauPlafond();
        Assert.Equal("Cette demande n'attend plus de décision.", CircuitPlafond.Decider(d, Dg, DecisionsPlafond.Accorder, 300_000m, null, null, T0));
        CircuitPlafond.DonnerAvis(d, Dc, DecisionsPlafond.Favorable, "Avis", T0);

        Assert.NotNull(CircuitPlafond.Decider(d, Dg, DecisionsPlafond.Accorder, null, null, null, T0));
        Assert.NotNull(CircuitPlafond.Decider(d, Dg, DecisionsPlafond.Accorder, 0m, null, null, T0));
        Assert.NotNull(CircuitPlafond.Decider(d, Dg, "autre", 300_000m, null, null, T0));
        Assert.Equal(StatutsPlafond.AttenteDirection, d.Statut);

        Assert.Null(CircuitPlafond.Decider(d, Dg, DecisionsPlafond.Accorder, 300_000m, " 60 jours ", " Garantie à fournir ", T0.AddDays(1)));
        Assert.Equal(StatutsPlafond.Accordee, d.Statut);
        Assert.Equal(300_000m, d.MontantAccorde);
        Assert.Equal("60 jours", d.ModaliteAccordee);
        Assert.Equal("Garantie à fournir", d.Conditions);
        Assert.Equal(Dg, d.DecisionParId);
    }

    [Fact]
    public void La_direction_peut_refuser_sans_montant()
    {
        var d = NouveauPlafond(avisDOffice: true);
        Assert.Null(CircuitPlafond.Decider(d, Dg, DecisionsPlafond.Refuser, null, null, "Trop risqué", T0));
        Assert.Equal(StatutsPlafond.Refusee, d.Statut);
        Assert.Null(d.MontantAccorde);
        Assert.Equal("Trop risqué", d.Conditions);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0.0, false)]
    [InlineData(-5.0, false)]
    [InlineData(1000.123, false)]
    [InlineData(1_000_000_000_000.0, false)]
    [InlineData(1000.5, true)]
    [InlineData(500000.0, true)]
    public void Le_montant_est_positif_a_deux_decimales_au_plus(double? saisi, bool valide)
    {
        decimal? montant = saisi is null ? null : (decimal)saisi;
        Assert.Equal(valide, CircuitPlafond.ErreurMontant(montant) is null);
    }

    [Fact]
    public void Une_demande_a_la_fois_par_societe()
    {
        Assert.Equal("Une demande de plafond est déjà en cours chez BECOMAR.", CircuitPlafond.ErreurDemande(true, "BECOMAR"));
        Assert.Null(CircuitPlafond.ErreurDemande(false, "BECOMAR"));
    }

    [Fact]
    public void Les_garanties_ont_un_libelle_et_une_demande_refusee_n_est_plus_en_cours()
    {
        Assert.All(CircuitPlafond.ToutesGaranties, g => Assert.False(string.IsNullOrWhiteSpace(CircuitPlafond.LibelleGarantie(g))));
        Assert.False(CircuitPlafond.EnCours(StatutsPlafond.Refusee));
        Assert.False(CircuitPlafond.EnCours(StatutsPlafond.Accordee));
    }
}
