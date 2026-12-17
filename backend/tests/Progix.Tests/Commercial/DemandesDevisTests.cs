using System.Security.Claims;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Identity.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>
/// Demandes de devis (décidées le 2026-12-14) : estimation indicative (devis validés des 12 derniers mois, même activité et même type, élargie à
/// l'activité seule, rien sous 3 devis, prestations additionnées), durée moyenne de réponse et retard, droits de la version 10 du catalogue.
/// </summary>
public class DemandesDevisTests
{
    private static readonly DateTime Maintenant = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    private static ReferencePrix Ref(string activite, string type, decimal prixM2, int ilYaJours = 10, decimal surface = 100) =>
        new(activite, type, Maintenant.AddDays(-ilYaJours), prixM2 * surface, surface);

    [Fact]
    public void Trois_devis_du_meme_type_donnent_la_surface_fois_le_prix_moyen_au_m2()
    {
        var refs = new[] { Ref("post_tension", "immeuble", 300), Ref("post_tension", "immeuble", 330), Ref("post_tension", "immeuble", 360),
            // Autre type et autre activité : écartés tant que la base « type » suffit.
            Ref("post_tension", "villa", 1000), Ref("reparation", "immeuble", 50) };
        var e = EstimationDevis.Estimer(500, "immeuble", ["post_tension"], refs, Maintenant);
        var a = Assert.Single(e.Activites);
        Assert.Equal(EstimationDevis.BaseType, a.Base);
        Assert.Equal(3, a.Devis);
        Assert.Equal(330m, a.PrixM2);
        Assert.Equal(165_000m, e.MontantHT);
        Assert.Equal(198_000m, e.MontantTTC);
        Assert.Equal(3, e.Devis);
        Assert.True(e.Disponible);
    }

    [Fact]
    public void Le_prix_moyen_est_la_moyenne_des_prix_au_m2_de_chaque_devis()
    {
        // 300 DH/m² sur 1 000 m² et 600 DH/m² sur 100 m² : moyenne des prix (450), pas le total divisé par la surface totale.
        var refs = new[] { Ref("post_tension", "immeuble", 300, surface: 1000), Ref("post_tension", "immeuble", 600), Ref("post_tension", "immeuble", 450) };
        Assert.Equal(450m, EstimationDevis.Estimer(10, "immeuble", ["post_tension"], refs, Maintenant).Activites[0].PrixM2);
    }

    [Fact]
    public void Moins_de_trois_devis_du_type_elargit_a_l_activite_seule()
    {
        var refs = new[] { Ref("post_tension", "immeuble", 300), Ref("post_tension", "villa", 400), Ref("post_tension", "radier", 500) };
        var a = EstimationDevis.Estimer(100, "immeuble", ["post_tension"], refs, Maintenant).Activites[0];
        Assert.Equal(EstimationDevis.BaseActivite, a.Base);
        Assert.Equal(3, a.Devis);
        Assert.Equal(400m, a.PrixM2);
        Assert.Equal(40_000m, a.MontantHT);
    }

    [Fact]
    public void Sans_trois_devis_de_l_activite_il_n_y_a_pas_d_estimation()
    {
        var refs = new[] { Ref("post_tension", "immeuble", 300), Ref("post_tension", "villa", 400),
            // Devis trop ancien (plus de 12 mois) ou sans surface : écartés.
            Ref("post_tension", "immeuble", 350, ilYaJours: 400), Ref("post_tension", "immeuble", 350, surface: 0) };
        var e = EstimationDevis.Estimer(100, "immeuble", ["post_tension"], refs, Maintenant);
        Assert.False(e.Disponible);
        Assert.Null(e.MontantHT);
        Assert.Null(e.MontantTTC);
        var a = Assert.Single(e.Activites);
        Assert.Equal(EstimationDevis.BaseAucune, a.Base);
        Assert.Equal(0, a.Devis);
        Assert.Null(a.MontantHT);
    }

    [Fact]
    public void Plusieurs_prestations_s_additionnent_et_le_total_manque_si_une_prestation_manque_d_historique()
    {
        var refs = new[]
        {
            Ref("post_tension", "immeuble", 300), Ref("post_tension", "immeuble", 300), Ref("post_tension", "immeuble", 300),
            Ref("reparation", "villa", 100), Ref("reparation", "radier", 100), Ref("reparation", "dallage", 100),
        };
        var e = EstimationDevis.Estimer(200, "immeuble", ["post_tension", "reparation"], refs, Maintenant);
        Assert.Equal(80_000m, e.MontantHT);
        Assert.Equal(96_000m, e.MontantTTC);
        Assert.Equal(6, e.Devis);
        Assert.Equal([EstimationDevis.BaseType, EstimationDevis.BaseActivite], e.Activites.Select(a => a.Base));

        var partielle = EstimationDevis.Estimer(200, "immeuble", ["post_tension", "inspection"], refs, Maintenant);
        Assert.Null(partielle.MontantHT);
        Assert.Equal(60_000m, partielle.Activites[0].MontantHT);
        Assert.Null(partielle.Activites[1].MontantHT);
    }

    [Fact]
    public void Duree_moyenne_de_reponse_sur_les_demandes_decidees_des_six_derniers_mois()
    {
        var demandes = new (string, DateTime, DateTime?)[]
        {
            (StatutsDemandeDevis.Validee, Maintenant.AddDays(-10), Maintenant.AddDays(-8)),   // 2 jours
            (StatutsDemandeDevis.Annulee, Maintenant.AddDays(-20), Maintenant.AddDays(-15)),  // 5 jours
            // Décidée il y a plus de 6 mois : hors indicateur.
            (StatutsDemandeDevis.Validee, Maintenant.AddMonths(-8), Maintenant.AddMonths(-7)),
            // En attente : 1 jour (dans le délai) et 4 jours (en retard avec le seuil de 3 jours).
            (StatutsDemandeDevis.EnAttente, Maintenant.AddDays(-1), null),
            (StatutsDemandeDevis.EnAttente, Maintenant.AddDays(-4), null),
        };
        var i = DelaisDemandes.Calculer(demandes, DelaisDemandes.SeuilParDefaut, Maintenant);
        Assert.Equal(3.5m, i.DureeMoyenneJours);
        Assert.Equal(2, i.Decidees);
        Assert.Equal(2, i.EnAttente);
        Assert.Equal(1, i.EnRetard);
        Assert.Equal(3, i.Seuil);
        // Seuil relevé à 5 jours : plus aucune en retard ; sans demande décidée, pas de durée moyenne.
        Assert.Equal(0, DelaisDemandes.Calculer(demandes, 5, Maintenant).EnRetard);
        Assert.Null(DelaisDemandes.Calculer(demandes.Where(d => d.Item1 == StatutsDemandeDevis.EnAttente), 3, Maintenant).DureeMoyenneJours);
    }

    [Fact]
    public void Une_demande_n_est_en_retard_qu_en_attente_et_au_dela_du_seuil()
    {
        Assert.False(DelaisDemandes.EnRetard(StatutsDemandeDevis.EnAttente, Maintenant.AddDays(-3), 3, Maintenant));
        Assert.True(DelaisDemandes.EnRetard(StatutsDemandeDevis.EnAttente, Maintenant.AddDays(-3).AddMinutes(-1), 3, Maintenant));
        Assert.False(DelaisDemandes.EnRetard(StatutsDemandeDevis.Validee, Maintenant.AddDays(-30), 3, Maintenant));
    }

    private static ClaimsPrincipal Personne(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role),
            .. Droits.Revendications(Droits.Origine(role))], "test"));

    [Fact]
    public void Version_10_le_commercial_cree_et_le_chef_de_projet_decide()
    {
        Assert.True(Droits.VersionCatalogue >= 10);
        Assert.True(Personne(Roles.TechnicoCommercial).Peut(Droits.ComDemandesDevis, Droits.Modification));
        Assert.False(Personne(Roles.TechnicoCommercial).Peut(Droits.DemandesDevisDecision));
        Assert.True(Personne(Roles.ChefProjet).Peut(Droits.DemandesDevisDecision));
        Assert.False(Personne(Roles.ChefProjet).Peut(Droits.ComDemandesDevis, Droits.Modification));
        Assert.True(Personne(Roles.Directeur).Peut(Droits.DemandesDevisDecision));
        Assert.False(Personne(Roles.Ingenieur).Peut(Droits.DemandesDevisDecision));
        // Une fonction d'origine réglée à la main reçoit les deux fonctionnalités à leur niveau d'origine, et rien d'autre.
        // (Les versions suivantes ajoutent leurs propres fonctionnalités : seules celles de la version 10 sont regardées ici.)
        var ajouts = DroitsFonctions.Completements(Roles.ChefProjet, 9).Where(x => Droits.FonctionnalitesCompletees[10].Contains(x.Code)).ToDictionary(x => x.Code, x => x.Niveau);
        Assert.Equal(new Dictionary<string, int> { [Droits.ComDemandesDevis] = Droits.Consultation, [Droits.DemandesDevisDecision] = Droits.Autorise }, ajouts);
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.ChefProjet, 10), x => Droits.FonctionnalitesCompletees[10].Contains(x.Code));
    }
}
