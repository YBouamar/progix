using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Étude d'un projet (décidée le 2026-12-26) : l'étape de chaque dalle, celle du projet et la date de livraison se calculent, rien ne se saisit.</summary>
public class EtudeProjetTests
{
    private static readonly DateOnly Jour = new(2027, 1, 15);
    private static readonly DateTime Fixee = new(2027, 1, 5, 10, 0, 0, DateTimeKind.Utc);

    private static string Etape(DevisDeDalle devis, bool chiffrage = false, bool dossier = false, Dalle? dalle = null) => EtapesEtude.Pour(dalle ?? new Dalle(), dossier, devis, chiffrage);

    [Theory]
    [InlineData(DevisDeDalle.Aucun, false, EtapesEtude.DevisAFaire)]
    [InlineData(DevisDeDalle.EnCours, false, EtapesEtude.DevisEnCours)]
    [InlineData(DevisDeDalle.Envoye, false, EtapesEtude.ChezClient)]
    [InlineData(DevisDeDalle.Expire, false, EtapesEtude.ChezClient)]
    [InlineData(DevisDeDalle.Valide, false, EtapesEtude.PreExecution)]
    [InlineData(DevisDeDalle.Valide, true, EtapesEtude.Fichiers)]
    // Dalle ajoutée après le devis : son devis reste à faire, même si le chiffrage du projet est validé.
    [InlineData(DevisDeDalle.Aucun, true, EtapesEtude.DevisAFaire)]
    public void L_etape_d_une_dalle_suit_son_devis_puis_la_pre_execution(DevisDeDalle devis, bool chiffrage, string attendue) => Assert.Equal(attendue, Etape(devis, chiffrage));

    [Fact]
    public void Terminee_par_ses_fichiers_valides_repris_ou_par_l_execution_commencee()
    {
        Assert.Equal(EtapesEtude.Terminee, Etape(DevisDeDalle.Aucun, dalle: new Dalle { FichiersValidesLe = Fixee }));
        Assert.Equal(EtapesEtude.Terminee, Etape(DevisDeDalle.Valide, dalle: new Dalle { FichiersValidesLe = Fixee, FichiersRepris = true }));
        Assert.Equal(EtapesEtude.Terminee, Etape(DevisDeDalle.Valide, dalle: new Dalle { EtapesFaites = 1 }));
        Assert.Equal(EtapesEtude.Terminee, Etape(DevisDeDalle.EnCours, dossier: true));
        // L'ancienne déclaration « étude terminée » ne compte plus.
        Assert.Equal(EtapesEtude.DevisAFaire, Etape(DevisDeDalle.Aucun, dalle: new Dalle { EtudeTermineeLe = Fixee }));
    }

    [Fact]
    public void Quatre_crans_du_devis_fait_aux_fichiers_valides()
    {
        Assert.Equal([0, 0, 1, 2, 3, 4], new[] { EtapesEtude.DevisAFaire, EtapesEtude.DevisEnCours, EtapesEtude.ChezClient, EtapesEtude.PreExecution, EtapesEtude.Fichiers, EtapesEtude.Terminee }.Select(EtapesEtude.Crans));
        Assert.All(EtapesEtude.Ordre, e => Assert.True(EtapesEtude.Labels.ContainsKey(e)));
    }

    [Fact]
    public void L_etape_du_projet_est_la_moins_avancee_de_ses_dalles_non_terminees()
    {
        Assert.Equal(EtapesEtude.DallesASaisir, EtapesEtude.DuProjet([]));
        Assert.Equal(EtapesEtude.PreExecution, EtapesEtude.DuProjet([EtapesEtude.Terminee, EtapesEtude.Fichiers, EtapesEtude.PreExecution]));
        Assert.Equal(EtapesEtude.DevisAFaire, EtapesEtude.DuProjet([EtapesEtude.ChezClient, EtapesEtude.DevisAFaire]));
        Assert.Equal(EtapesEtude.Terminee, EtapesEtude.DuProjet([EtapesEtude.Terminee, EtapesEtude.Terminee]));
    }

    private static string Situation(int? ecart, string phase, string[] etapes, DateTime? valide = null) =>
        DateEtude.Situation(ecart is int e ? Jour.AddDays(e) : null, phase, Fixee, etapes, valide, Jour);

    [Theory]
    [InlineData(-1, DateEtude.Retard)]
    [InlineData(0, DateEtude.Proche)]
    [InlineData(1, DateEtude.Proche)]
    [InlineData(2, DateEtude.AVenir)]
    [InlineData(null, DateEtude.SansDate)]
    public void Retard_une_fois_la_date_passee_orange_aujourd_hui_et_demain(int? ecart, string attendue) =>
        Assert.Equal(attendue, Situation(ecart, DateEtude.PourLeDevis, [EtapesEtude.DevisEnCours]));

    [Fact]
    public void Suspendue_quand_tout_attend_le_client_jamais_en_retard()
    {
        Assert.Equal(DateEtude.Attente, Situation(-10, DateEtude.PourLeDevis, [EtapesEtude.ChezClient, EtapesEtude.Terminee]));
        Assert.Equal(DateEtude.Attente, Situation(null, DateEtude.PourLeDevis, [EtapesEtude.ChezClient]));
        // Une dalle dont le devis reste à faire : l'étude continue.
        Assert.Equal(DateEtude.Retard, Situation(-10, DateEtude.PourLeDevis, [EtapesEtude.ChezClient, EtapesEtude.DevisAFaire]));
    }

    [Fact]
    public void A_l_acceptation_la_date_du_devis_ne_vaut_plus_celle_fixee_pendant_l_attente_si()
    {
        var apres = Fixee.AddDays(3);
        Assert.Equal(DateEtude.Nouvelle, Situation(-1, DateEtude.PourLeDevis, [EtapesEtude.PreExecution], apres));
        Assert.Equal(DateEtude.Nouvelle, Situation(20, DateEtude.PourLeDevis, [EtapesEtude.PreExecution], apres));
        Assert.Equal(DateEtude.AVenir, Situation(20, DateEtude.PourLaSuite, [EtapesEtude.PreExecution], apres));
        // Date fixée pour le devis d'une dalle ajoutée, après l'acceptation du premier devis : elle vaut.
        Assert.Equal(DateEtude.Retard, Situation(-1, DateEtude.PourLeDevis, [EtapesEtude.PreExecution, EtapesEtude.DevisAFaire], Fixee.AddDays(-3)));
        // Sans date, il n'y a rien à renouveler ; l'étude finie, plus rien à surveiller.
        Assert.Equal(DateEtude.SansDate, Situation(null, DateEtude.PourLeDevis, [EtapesEtude.PreExecution], apres));
        Assert.Equal(DateEtude.Terminee, Situation(-1, DateEtude.PourLaSuite, [EtapesEtude.Terminee], apres));
    }

    [Fact]
    public void La_date_retient_l_etape_pour_laquelle_elle_est_fixee()
    {
        Assert.Equal(DateEtude.PourLeDevis, DateEtude.Phase([]));
        Assert.Equal(DateEtude.PourLeDevis, DateEtude.Phase([EtapesEtude.ChezClient, EtapesEtude.DevisEnCours]));
        Assert.Equal(DateEtude.PourLaSuite, DateEtude.Phase([EtapesEtude.ChezClient, EtapesEtude.Terminee]));
        Assert.Equal(DateEtude.PourLaSuite, DateEtude.Phase([EtapesEtude.PreExecution]));
    }

    [Fact]
    public void Qui_affecte_et_qui_s_affecte()
    {
        Assert.Equal([Roles.Directeur, Roles.ChefProjet, Roles.IngenieurChef], Policies.RolesAffectationEtude);
        Assert.Equal([Roles.Ingenieur, Roles.IngenieurChef], EtudeProjet.RolesIngenieur);
        Assert.Equal([Roles.Directeur, Roles.ChefProjet, Roles.IngenieurChef, Roles.Ingenieur], EtudeProjet.RolesVue);
    }
}
