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

    // ----- Rangement de la page, jour par jour (2026-12-26)

    [Theory]
    [InlineData(DateEtude.Retard, RangementEtudes.Jour)]
    [InlineData(DateEtude.Proche, RangementEtudes.Jour)]
    [InlineData(DateEtude.AVenir, RangementEtudes.Jour)]
    [InlineData(DateEtude.SansDate, RangementEtudes.APlanifier)]
    [InlineData(DateEtude.Nouvelle, RangementEtudes.APlanifier)]
    [InlineData(DateEtude.Attente, RangementEtudes.Client)]
    public void Un_projet_se_range_a_son_jour_a_planifier_ou_chez_le_client(string situation, string groupe) => Assert.Equal(groupe, RangementEtudes.Groupe(situation));

    private static readonly List<string> Sans = Enumerable.Range(1, 130).Select(i => $"s{i}").ToList();
    private static readonly List<string> Client = Enumerable.Range(1, 12).Select(i => $"c{i}").ToList();
    private static readonly List<(string, DateOnly)> Dates = Enumerable.Range(0, 25).Select(i => ($"d{i}", Jour.AddDays(i / 5))).ToList();

    [Fact]
    public void Les_groupes_sans_jour_ne_repoussent_pas_les_jours_et_gardent_leur_vrai_nombre()
    {
        var p = RangementEtudes.Decouper(Sans, Dates, Client, 1, 20, false, false);
        Assert.Equal((10 + 20 + 10, 1, 25), (p.Items.Count, p.Page, p.Dates));
        Assert.Equal(new GroupeEtudes(RangementEtudes.APlanifier, null, 130, 10), p.Groupes[0]);
        Assert.Equal([Jour, Jour.AddDays(1), Jour.AddDays(2), Jour.AddDays(3)], p.Groupes.Where(g => g.Code == RangementEtudes.Jour).Select(g => g.Date!.Value));
        Assert.Equal(new GroupeEtudes(RangementEtudes.Client, null, 12, 10), p.Groupes[^1]);
        Assert.Equal(["s1", "d0", "c10"], new[] { p.Items[0], p.Items[10], p.Items[^1] });
        // Tout voir ne change pas les jours montrés.
        var tout = RangementEtudes.Decouper(Sans, Dates, Client, 1, 20, true, true);
        Assert.Equal((130 + 20 + 12, 130, 12), (tout.Items.Count, tout.Groupes[0].Montres, tout.Groupes[^1].Montres));
    }

    [Fact]
    public void Un_jour_coupe_par_la_page_garde_son_total_et_les_groupes_vides_disparaissent()
    {
        // Sept par page : le deuxième jour commence en page 1 et finit en page 2.
        var p = RangementEtudes.Decouper(Sans, Dates, Client, 2, 7, false, false);
        Assert.Equal([new GroupeEtudes(RangementEtudes.Jour, Jour.AddDays(1), 5, 3), new GroupeEtudes(RangementEtudes.Jour, Jour.AddDays(2), 5, 4)], p.Groupes.Where(g => g.Code == RangementEtudes.Jour));
        // « À planifier » reste en tête de la première page seulement.
        Assert.DoesNotContain(p.Groupes, g => g.Code == RangementEtudes.APlanifier);
        Assert.Equal(4, RangementEtudes.Decouper(Sans, Dates, Client, 99, 7, false, false).Page);
        Assert.Empty(RangementEtudes.Decouper(new List<string>(), [], [], 3, 20, false, false).Groupes);
        Assert.Equal(1, RangementEtudes.Decouper(new List<string>(), [], [], 3, 20, false, false).Page);
    }

    [Theory]
    [InlineData("aujourdhui", 0, true)]
    [InlineData("aujourdhui", 1, false)]
    // Le 15 janvier 2027 est un vendredi : la semaine va du lundi 11 au dimanche 17.
    [InlineData("semaine", -4, true)]
    [InlineData("semaine", -5, false)]
    [InlineData("semaine", 2, true)]
    [InlineData("semaine", 3, false)]
    [InlineData("retard", -1, true)]
    [InlineData("retard", 0, false)]
    [InlineData("sans_date", 0, false)]
    [InlineData(null, 40, true)]
    public void Le_filtre_par_date_suit_celui_du_planning(string? quand, int ecart, bool garde) =>
        Assert.Equal(garde, RangementEtudes.Retient(quand, null, null, RangementEtudes.Jour, Jour.AddDays(ecart), Jour));

    [Fact]
    public void Une_periode_ne_garde_que_ses_jours_jamais_une_date_suspendue()
    {
        bool Garde(int? du, int? au, string groupe, int ecart) => RangementEtudes.Retient(null, du is int a ? Jour.AddDays(a) : null, au is int b ? Jour.AddDays(b) : null, groupe, Jour.AddDays(ecart), Jour);
        Assert.True(Garde(-1, 1, RangementEtudes.Jour, 1));
        Assert.True(Garde(-1, null, RangementEtudes.Jour, 90));
        Assert.False(Garde(-1, 1, RangementEtudes.Jour, 2));
        Assert.False(Garde(-1, 1, RangementEtudes.Client, 0));
        Assert.False(Garde(-1, 1, RangementEtudes.APlanifier, 0));
        Assert.True(RangementEtudes.Retient("sans_date", null, null, RangementEtudes.APlanifier, null, Jour));
        Assert.False(RangementEtudes.Retient("sans_date", null, null, RangementEtudes.Client, null, Jour));
        Assert.False(RangementEtudes.Retient("semaine", null, null, RangementEtudes.Client, Jour, Jour));
    }

    // ----- Avis d'échéance : la veille, le jour même, en retard

    [Fact]
    public void La_veille_le_jour_et_le_retard_se_suivent_au_jour_du_Maroc()
    {
        var livraison = new DateOnly(2026, 9, 10);
        string? A(DateTime utc) => EcheanceEtude.Pour(livraison, HeureMaroc.Jour(utc))?.Genre;
        static DateTime Utc(int jour, int heure, int minute = 0) => new(2026, 9, jour, heure, minute, 0, DateTimeKind.Utc);
        // GMT+1 avant le 20 septembre 2026 : le jour change à 23 h en temps universel.
        Assert.Null(A(Utc(8, 22, 59)));
        Assert.Equal(EcheanceEtude.Veille, A(Utc(8, 23)));
        Assert.Equal(EcheanceEtude.Veille, A(Utc(9, 22, 59)));
        Assert.Equal(EcheanceEtude.Jour, A(Utc(9, 23)));
        Assert.Equal(EcheanceEtude.Jour, A(Utc(10, 22, 59)));
        Assert.Equal(EcheanceEtude.Retard, A(Utc(10, 23)));
        Assert.Equal(Utc(8, 23), EcheanceEtude.Pour(livraison, new DateOnly(2026, 9, 9))!.Value.Debut);
        Assert.Equal(Utc(9, 23), EcheanceEtude.Pour(livraison, livraison)!.Value.Debut);
        // Le retard commence une fois, au lendemain, et ne bouge plus.
        Assert.Equal(Utc(10, 23), EcheanceEtude.Pour(livraison, new DateOnly(2026, 9, 11))!.Value.Debut);
        Assert.Equal(Utc(10, 23), EcheanceEtude.Pour(livraison, new DateOnly(2026, 11, 30))!.Value.Debut);
    }

    [Theory]
    // L'ingénieur d'étude : les trois.
    [InlineData(EcheanceEtude.Veille, true, true, false, false, true)]
    [InlineData(EcheanceEtude.Jour, true, true, false, false, true)]
    [InlineData(EcheanceEtude.Retard, true, true, false, false, true)]
    // Les responsables : le retard ; la veille et le jour même, seulement sans ingénieur en activité.
    [InlineData(EcheanceEtude.Veille, false, true, true, true, false)]
    [InlineData(EcheanceEtude.Jour, false, true, true, true, false)]
    [InlineData(EcheanceEtude.Retard, false, true, true, true, true)]
    [InlineData(EcheanceEtude.Veille, false, false, true, true, true)]
    [InlineData(EcheanceEtude.Jour, false, false, true, true, true)]
    // En lecture seule : le retard se suit, la veille va à qui peut affecter.
    [InlineData(EcheanceEtude.Jour, false, false, false, true, false)]
    [InlineData(EcheanceEtude.Retard, false, false, false, true, true)]
    // Un autre ingénieur : rien.
    [InlineData(EcheanceEtude.Retard, false, true, false, false, false)]
    public void Qui_recoit_quoi(string genre, bool sienne, bool ingenieurActif, bool affecte, bool voitTout, bool attendu) =>
        Assert.Equal(attendu, EcheanceEtude.Destinataire(genre, sienne, ingenieurActif, affecte, voitTout));
}
