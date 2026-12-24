using System.Security.Claims;
using Progix.Modules.Identity.Infrastructure;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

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
        foreach (var etat in new[] { EtatsDemande.Envoyee, EtatsDemande.Annulee })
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
    [InlineData(EtatsDemande.Annulee, false, false, false, false, true, false, false)]
    public void Chaque_etat_a_ses_gestes(string etat, bool commencer, bool envoyer, bool annulerEnvoi, bool annuler, bool retablir, bool modifier, bool transformer)
    {
        var d = Demande(etat, etat == EtatsDemande.AAffecter ? 0 : 1);
        Assert.Equal((commencer, envoyer, annulerEnvoi, annuler, retablir, modifier, transformer),
            (d.RefusCommencer() is null, d.RefusEnvoyer() is null, d.RefusAnnulerEnvoi() is null, d.RefusAnnuler() is null, d.RefusRetablir() is null, d.RefusModifier() is null, d.RefusTransformer() is null));
    }

    /// <summary>Droits de départ, comme en production : direction, administratif, ingénieurs et commerciaux y écrivent ; seule la direction affecte.</summary>
    [Fact]
    public void Le_planning_s_ouvre_aux_memes_fonctions_qu_en_production()
    {
        static ClaimsPrincipal Personne(string role) => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role), .. Droits.Revendications(Droits.Origine(role))], "test"));
        string[] ecrivent = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.Administrateur, Roles.AgentCommercial, Roles.TechnicoCommercial, Roles.IngenieurChef, Roles.Ingenieur];
        foreach (var role in Roles.All.Select(r => r.Code))
        {
            Assert.Equal(ecrivent.Contains(role), AccesPlanning.Voit(Personne(role)));
            Assert.Equal(ecrivent.Contains(role), AccesPlanning.Ecrit(Personne(role)));
            Assert.Equal(role is Roles.Directeur or Roles.ChefProjet, AccesPlanning.Dirige(Personne(role)));
            Assert.Equal(role is Roles.Directeur or Roles.ChefProjet or Roles.IngenieurChef, AccesPlanning.Affecte(Personne(role)));
        }
        // Une fonction déjà réglée à la main reçoit les nouvelles fonctionnalités, au niveau d'origine.
        Assert.True(Droits.VersionCatalogue >= 18);
        static bool DeLaVersion17((string Code, int Niveau) x) => Droits.FonctionnalitesCompletees[17].Contains(x.Code);
        Assert.Equal([(Droits.Planning, Droits.Modification), (Droits.PlanningAffectation, Droits.Autorise), (Droits.InformationsAvis, Droits.Autorise)], DroitsFonctions.Completements(Roles.ChefProjet, 16).Where(DeLaVersion17));
        Assert.Equal([(Droits.Planning, Droits.Modification)], DroitsFonctions.Completements(Roles.Ingenieur, 16).Where(DeLaVersion17));
        Assert.Contains((Droits.PlanningIngenieurs, Droits.Autorise), DroitsFonctions.Completements(Roles.IngenieurChef, 17));
        Assert.Equal([(Droits.FichiersDallesValidation, Droits.Autorise)], DroitsFonctions.Completements(Roles.Ingenieur, 17));
        Assert.Empty(DroitsFonctions.Completements(Roles.Dessinateur, 16));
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

    [Fact]
    public void Une_demande_de_devis_en_attente_n_a_aucun_geste_dans_le_planning()
    {
        var d = Demande(EtatsDemande.AAffecter, 0);
        (d.DemandeDevisId, d.DemandeDevisCode) = (Guid.NewGuid(), "DDV-00001-2026");
        foreach (var refus in new[] { d.RefusSaisir(), d.RefusModifier(), d.RefusCommencer(), d.RefusEnvoyer(), d.RefusAnnuler(), d.RefusTransformer() }) Assert.Contains("DDV-00001-2026", refus);
        Assert.NotNull(d.RefusRetablir());
        // Annulée sur son écran, elle ne se rétablit pas ; validée puis annulée ici, elle se rétablit.
        d.Annuler("Hors zone", "Karim");
        Assert.Contains("ne se rétablit pas", d.RefusRetablir());
        var (projet, ingenieur) = (Guid.NewGuid(), Guid.NewGuid());
        d.ValiderDemandeDevis(projet, ingenieur, "Salma", Jour, "Karim");
        Assert.Equal((EtatsDemande.EnCours, projet, Jour, null), (d.Etat, d.ProjetId, d.DateLimite, d.AnnulationMotif));
        d.Annuler("Client perdu", "Karim");
        Assert.Null(d.RefusRetablir());
        // Rejouée, la validation ne la rouvre pas.
        d.ValiderDemandeDevis(projet, ingenieur, "Salma", Jour, "Karim");
        Assert.Equal(EtatsDemande.Annulee, d.Etat);
        d.Retablir();
        Assert.Equal(EtatsDemande.EnCours, d.Etat);
    }
}
