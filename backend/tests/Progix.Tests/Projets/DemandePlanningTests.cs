using Progix.Modules.Projets.Domain;

namespace Progix.Tests.Projets;

/// <summary>Planning des demandes (décidé le 2026-12-23) : états, transitions et alertes, sans base.</summary>
public class DemandePlanningTests
{
    private static readonly DateOnly Jour = new(2026, 12, 23);

    private static DemandePlanning Demande(string etat, int ingenieurs = 1) => new()
    {
        Libelle = "Villa Anfa", Etat = etat,
        Ingenieurs = [.. Enumerable.Range(0, ingenieurs).Select(i => new IngenieurDemande { UserId = Guid.NewGuid(), UserNom = $"Ingénieur {i}", Ordre = i })],
    };

    [Theory]
    [InlineData(-30, AlerteDemande.Retard)]
    [InlineData(-1, AlerteDemande.Retard)]
    [InlineData(0, AlerteDemande.Proche)]
    [InlineData(1, AlerteDemande.Proche)]
    [InlineData(2, AlerteDemande.Aucune)]
    public void L_alerte_est_orange_aujourd_hui_et_demain_rouge_ensuite(int ecart, string attendue)
    {
        foreach (var etat in new[] { EtatsDemande.AAffecter, EtatsDemande.Affectee, EtatsDemande.EnCours })
            Assert.Equal(attendue, AlerteDemande.Pour(Jour.AddDays(ecart), etat, Jour));
        // Envoyée ou annulée : plus rien à surveiller.
        foreach (var etat in new[] { EtatsDemande.Envoyee, EtatsDemande.Validee, EtatsDemande.Annulee })
            Assert.Equal(AlerteDemande.Aucune, AlerteDemande.Pour(Jour.AddDays(ecart), etat, Jour));
    }

    [Fact]
    public void Sans_date_limite_il_n_y_a_pas_d_alerte() => Assert.Equal(AlerteDemande.Aucune, AlerteDemande.Pour(null, EtatsDemande.AAffecter, Jour));

    /// <summary>Gestes permis dans chaque état : commencer, envoyer, annuler l'envoi, annuler, rétablir, modifier, transformer.</summary>
    [Theory]
    [InlineData(EtatsDemande.AAffecter, false, false, false, true, false, true, false)]
    [InlineData(EtatsDemande.Affectee, true, false, false, true, false, true, false)]
    [InlineData(EtatsDemande.EnCours, false, true, false, true, false, true, true)]
    [InlineData(EtatsDemande.Envoyee, false, false, true, false, false, true, true)]
    [InlineData(EtatsDemande.Validee, false, false, false, false, false, false, false)]
    [InlineData(EtatsDemande.Annulee, false, false, false, false, true, false, false)]
    public void Chaque_etat_a_ses_gestes(string etat, bool commencer, bool envoyer, bool annulerEnvoi, bool annuler, bool retablir, bool modifier, bool transformer)
    {
        var d = Demande(etat, etat == EtatsDemande.AAffecter ? 0 : 1);
        Assert.Equal((commencer, envoyer, annulerEnvoi, annuler, retablir, modifier, transformer),
            (d.RefusCommencer() is null, d.RefusEnvoyer() is null, d.RefusAnnulerEnvoi() is null, d.RefusAnnuler() is null, d.RefusRetablir() is null, d.RefusModifier() is null, d.RefusTransformer() is null));
    }

    /// <summary>Ingénieurs et date limite : figés une fois la demande envoyée ou annulée, même si ses informations se modifient encore (2026-12-24).</summary>
    [Theory]
    [InlineData(EtatsDemande.AAffecter, true)]
    [InlineData(EtatsDemande.EnCours, true)]
    [InlineData(EtatsDemande.Envoyee, false)]
    [InlineData(EtatsDemande.Annulee, false)]
    public void L_affectation_s_arrete_a_l_envoi(string etat, bool permise) => Assert.Equal(permise, Demande(etat).RefusAffecter() is null);

    [Fact]
    public void Une_demande_ne_se_transforme_qu_une_fois()
    {
        var d = Demande(EtatsDemande.EnCours);
        d.ProjetId = Guid.NewGuid();
        Assert.Contains("déjà", d.RefusTransformer());
    }

    [Fact]
    public void L_etat_suit_les_ingenieurs_tant_que_le_travail_n_a_pas_commence()
    {
        var d = Demande(EtatsDemande.AAffecter);
        d.SuivreAffectation();
        Assert.Equal(EtatsDemande.Affectee, d.Etat);
        d.Ingenieurs.Clear();
        d.SuivreAffectation();
        Assert.Equal(EtatsDemande.AAffecter, d.Etat);
        // Commencée, elle reste en cours quels que soient les changements d'ingénieurs.
        d = Demande(EtatsDemande.Affectee);
        d.Commencer("Salma");
        d.SuivreAffectation();
        Assert.Equal((EtatsDemande.EnCours, "Salma"), (d.Etat, d.CommencePar));
    }

    /// <summary>Décidé le 2026-12-30 : se valide une demande envoyée, ou devenue un projet.</summary>
    [Theory]
    [InlineData(EtatsDemande.AAffecter, false, false)]
    [InlineData(EtatsDemande.EnCours, false, false)]
    [InlineData(EtatsDemande.EnCours, true, true)]
    [InlineData(EtatsDemande.Envoyee, false, true)]
    [InlineData(EtatsDemande.Envoyee, true, true)]
    [InlineData(EtatsDemande.Validee, true, false)]
    [InlineData(EtatsDemande.Annulee, true, false)]
    public void Se_valide_une_demande_envoyee_ou_devenue_un_projet(string etat, bool projet, bool permise)
    {
        var d = Demande(etat);
        if (projet) d.ProjetId = Guid.NewGuid();
        Assert.Equal(permise, d.RefusValider() is null);
        Assert.Equal(etat == EtatsDemande.Validee, d.RefusAnnulerValidation() is null);
    }

    [Fact]
    public void Une_validation_annulee_rend_la_demande_a_son_etat()
    {
        var d = Demande(EtatsDemande.EnCours);
        d.Valider("Karim");
        Assert.Equal((EtatsDemande.Validee, "Karim"), (d.Etat, d.ValideePar));
        Assert.DoesNotContain(d.Etat, EtatsDemande.AuPlanning);
        d.AnnulerValidation();
        Assert.Equal((EtatsDemande.EnCours, null, null), (d.Etat, d.ValideeLe, d.ValideePar));
        // Devis envoyé pendant qu'elle était validée : elle revient envoyée.
        d.Valider("Karim");
        d.NoterEnvoi("Salma");
        Assert.Equal(EtatsDemande.Validee, d.Etat);
        d.AnnulerValidation();
        Assert.Equal((EtatsDemande.Envoyee, true), (d.Etat, d.EnvoyeeParDevis));
    }

    [Fact]
    public void L_envoi_annule_revient_en_cours_et_une_demande_retablie_retrouve_son_etat()
    {
        var d = Demande(EtatsDemande.Affectee);
        d.Commencer("Salma");
        d.Envoyer("Salma", parDevis: true);
        Assert.Equal((EtatsDemande.Envoyee, true), (d.Etat, d.EnvoyeeParDevis));
        d.AnnulerEnvoi();
        Assert.Equal((EtatsDemande.EnCours, null, false), (d.Etat, d.EnvoyeeLe, d.EnvoyeeParDevis));
        d.Annuler("Client perdu", "Karim");
        Assert.Equal((EtatsDemande.Annulee, "Client perdu"), (d.Etat, d.AnnulationMotif));
        d.Retablir();
        Assert.Equal((EtatsDemande.EnCours, null), (d.Etat, d.AnnulationMotif));

        foreach (var (nb, etat) in new[] { (0, EtatsDemande.AAffecter), (2, EtatsDemande.Affectee) })
        {
            d = Demande(etat, nb);
            d.Annuler("Doublon", "Karim");
            d.Retablir();
            Assert.Equal(etat, d.Etat);
        }
    }
}
