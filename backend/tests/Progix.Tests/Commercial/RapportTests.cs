using ClosedXML.Excel;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>
/// Rapport hebdomadaire (lot 9b) : une ligne par commercial suivi plus « Autres et non affecté », pour que chaque total égale celui de l'écran
/// (CA de l'année, carnet, balance) ; formules reprises des lots 9a et 10 ; deux onglets comme le « Rapport global » d'Accroch'.
/// </summary>
public class RapportTests
{
    private static readonly DateOnly J = new(2026, 12, 13);
    private static readonly Guid Ali = Guid.NewGuid(), Sara = Guid.NewGuid(), Autre = Guid.NewGuid();
    private static readonly Guid ClientA = Guid.NewGuid(), ClientB = Guid.NewGuid(), ClientC = Guid.NewGuid();

    private static LigneAttribuee Ca(Guid client, Guid? commercial, DateOnly date, decimal montant) =>
        new(new LigneChiffreAffaires(SourcesPieces.Projets, TypesPiece.Facture, Guid.NewGuid(), "FAC", Entites.Bbr, client, null, null, "post_tension", date, montant, montant * 1.2m),
            commercial, commercial is null ? null : "Nom pièce", commercial is null ? OriginesAttribution.NonAffecte : OriginesAttribution.Titulaire, null);

    private static StatCommercialSuivi Stat(Guid id, string nom, decimal objectif, decimal attendu, decimal realise, decimal caMois) =>
        new(id, nom, null, objectif, attendu, realise, Statistiques.Realisation(realise, attendu), 0, 0, 0, 0, 0, 0, caMois);

    private static Affaire Affaire(Guid commercial, string statut, DateTime creeLe, DateOnly? accroche = null, string code = "AFF-00001-2026", decimal? ca = 100_000m) =>
        new() { CommercialId = commercial, CommercialNom = "Nom affaire", Statut = statut, CreatedAt = creeLe, DateAccroche = accroche, Entite = Entites.Bbr, Code = code, Projet = "Projet " + code, CaEstime = ca };

    private static SoldeBalance Solde(decimal moins20 = 0, decimal de40a60 = 0, decimal de60a90 = 0, decimal plus180 = 0, decimal bl = 0, decimal impayes = 0) =>
        new([moins20, 0, de40a60, de60a90, 0, 0, plus180], 0, impayes, 0, bl);

    private static LigneBalanceVue Balance(Guid client, Guid? commercial, SoldeBalance s, decimal recouvre = 0) =>
        new(new LigneBalance(client, Entites.Bbr, s, recouvre, 0, 0), commercial, null, null);

    private static RetourImpaye Retour(Guid client, decimal montant, bool regularise = false) =>
        new(SourcesPieces.Projets, Guid.NewGuid(), Entites.Bbr, client, null, "cheque", null, montant, J.AddDays(-20), J.AddDays(-10), null, regularise);

    /// <summary>Jeu commun : Ali et Sara suivis ; une troisième personne et du « Non affecté » hors équipe.</summary>
    private static ModeleRapport Jeu()
    {
        var lignes = new List<LigneAttribuee>
        {
            Ca(ClientA, Ali, new DateOnly(2026, 3, 5), 300_000m), Ca(ClientA, Ali, new DateOnly(2026, 12, 2), 100_000m), Ca(ClientB, Ali, new DateOnly(2026, 12, 4), 50_000m),
            Ca(ClientC, Sara, new DateOnly(2026, 6, 1), 200_000m),
            Ca(ClientC, Autre, new DateOnly(2026, 12, 10), 70_000m), Ca(ClientB, null, new DateOnly(2026, 11, 3), -10_000m),
        };
        var suivi = new SuiviEquipe(2026, 0.95m, false,
            [Stat(Ali, "Ali", 1_000_000m, 950_000m, 450_000m, 150_000m), Stat(Sara, "Sara", 0, 0, 200_000m, 0)], lignes);

        var carnet = new CarnetLu(
            [
                new LigneCarnet(Affaire(Ali, StatutsAffaire.Accrochee, new DateTime(2026, 2, 1)), ClientA, new ValeurCarnet(OriginesCarnet.Pieces, 500_000m, 200_000m)),
                new LigneCarnet(Affaire(Autre, StatutsAffaire.Accrochee, new DateTime(2025, 2, 1)), ClientC, new ValeurCarnet(OriginesCarnet.Estime, 80_000m, 0)),
            ],
            new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30),
            [Ca(ClientA, Ali, new DateOnly(2026, 10, 1), 150_000m), Ca(ClientB, null, new DateOnly(2026, 11, 3), -10_000m)]);

        var balance = new BalanceLue(J,
            [
                Balance(ClientA, Ali, Solde(moins20: 10_000m, de40a60: 20_000m, de60a90: 30_000m, bl: 5_000m, impayes: 8_000m), recouvre: 12_000m),
                Balance(ClientC, null, Solde(plus180: 40_000m)),
            ],
            [Retour(ClientA, 8_000m)]);

        var affaires = new List<Affaire>
        {
            Affaire(Ali, StatutsAffaire.Accrochee, new DateTime(2026, 2, 1), new DateOnly(2026, 4, 1), "AFF-00001-2026"),
            Affaire(Ali, StatutsAffaire.Ratee, new DateTime(2026, 3, 1), code: "AFF-00002-2026"),
            Affaire(Ali, StatutsAffaire.Negociation, new DateTime(2026, 5, 1), code: "AFF-00003-2026"),
            Affaire(Sara, StatutsAffaire.Contact, new DateTime(2026, 1, 15), code: "AFF-00004-2026"),
            Affaire(Autre, StatutsAffaire.Accrochee, new DateTime(2025, 2, 1), new DateOnly(2026, 1, 20), "AFF-00009-2025"),
        };
        var noms = new Dictionary<Guid, string> { [Ali] = "Ali", [Sara] = "Sara", [Autre] = "Zineb" };
        return RapportHebdo.Construire(J, Entites.Bbr, suivi, carnet, balance, affaires, new Dictionary<Guid, string>(), noms);
    }

    [Fact]
    public void Chaque_total_du_rapport_egale_celui_de_son_ecran_grace_a_la_ligne_des_autres()
    {
        var m = Jeu();
        // CA : total de l'année (équipe + hors équipe, « Non affecté » compris), comme /objectifs.
        Assert.Equal(710_000m, m.Ca.Sum(l => l.CumulAnnee));
        var autres = m.Ca.Single(l => l.CommercialId is null);
        Assert.Equal((RapportHebdo.LibelleAutres, 60_000m, 70_000m, 0m), (autres.Nom, autres.CumulAnnee, autres.CaMois, autres.ObjectifAnnuel));
        // Carnet : reste total du carnet (300 000 + 80 000) ; balance : total du jour (65 000 + 40 000).
        Assert.Equal(380_000m, m.Affaires.Sum(l => l.Carnet));
        Assert.Equal(105_000m, m.Recouvrement.Sum(l => l.Total));
        Assert.Equal(RapportHebdo.LibelleSansCommercial, m.Recouvrement.Single(l => l.CommercialId is null).Nom);
    }

    [Fact]
    public void Les_lignes_des_commerciaux_reprennent_les_chiffres_du_suivi()
    {
        var ali = Jeu().Ca.Single(l => l.CommercialId == Ali);
        Assert.Equal((150_000m, 450_000m, 950_000m, 1_000_000m), (ali.CaMois, ali.CumulAnnee, ali.ObjectifADate, ali.ObjectifAnnuel));
        Assert.Equal(Statistiques.Realisation(450_000m, 950_000m), ali.Realisation);
        Assert.Equal(2, ali.NombreClients);
    }

    [Fact]
    public void Affaires_prospectees_et_accrochees_de_l_annee_carnet_et_carnet_en_mois_de_CA()
    {
        var m = Jeu();
        var ali = m.Affaires.Single(l => l.CommercialId == Ali);
        // 3 créées en 2026, 1 accrochée en 2026 : transformation 33,3 % ; carnet 300 000 ÷ (150 000 ÷ 3) = 6 mois.
        Assert.Equal((3, 1, 33.3m, 300_000m, 6m), (ali.Prospectees, ali.Accrochees, ali.Transformation, ali.Carnet, ali.CarnetEnMois));
        var sara = m.Affaires.Single(l => l.CommercialId == Sara);
        Assert.Equal((1, 0, 0m, (decimal?)null), (sara.Prospectees, sara.Accrochees, sara.Carnet, sara.CarnetEnMois));
        // Les autres : l'affaire créée en 2025 et accrochée en 2026, son carnet estimé ; CA des trois mois négatif : pas de visibilité.
        var autres = m.Affaires.Single(l => l.CommercialId is null);
        Assert.Equal((0, 1, 80_000m, (decimal?)null), (autres.Prospectees, autres.Accrochees, autres.Carnet, autres.CarnetEnMois));
    }

    [Fact]
    public void Recouvrement_plus_de_40_et_60_jours_impayes_jamais_ajoutes_et_recouvre_de_la_semaine()
    {
        var ali = Jeu().Recouvrement.Single(l => l.CommercialId == Ali);
        Assert.Equal((50_000m, 30_000m, 8_000m, 12_000m), (ali.Plus40, ali.Plus60, ali.Impayes, ali.RecouvreSemaine));
        // Total = tranches + bons non facturés ; l'impayé est déjà dans les tranches (D15).
        Assert.Equal(65_000m, ali.Total);
    }

    [Fact]
    public void Sans_chiffre_hors_equipe_il_n_y_a_pas_de_ligne_des_autres()
    {
        var suivi = new SuiviEquipe(2026, 1, false, [Stat(Ali, "Ali", 0, 0, 10m, 0)], [Ca(ClientA, Ali, new DateOnly(2026, 2, 1), 10m)]);
        var m = RapportHebdo.Construire(J, null, suivi, new CarnetLu([], J, J, []), new BalanceLue(J, [], []), [], new Dictionary<Guid, string>(), new Dictionary<Guid, string>());
        Assert.Single(m.Ca);
        Assert.Single(m.Affaires);
        Assert.Single(m.Recouvrement);
    }

    [Fact]
    public void Les_affaires_en_cours_sont_triees_par_commercial_puis_par_date_de_creation()
    {
        var enCours = Jeu().EnCours;
        Assert.Equal(["AFF-00003-2026", "AFF-00004-2026"], enCours.Select(a => a.Code).ToArray());
        Assert.Equal(("Ali", "Négociation", "BECOMAR"), (enCours[0].Commercial, enCours[0].Statut, enCours[0].Societe));
    }

    [Theory]
    [InlineData(2026, 12, 13, 50)]
    [InlineData(2027, 1, 1, 53)]
    [InlineData(2026, 1, 5, 2)]
    public void La_semaine_du_rapport_est_la_semaine_ISO(int a, int m, int j, int semaine) =>
        Assert.Equal(semaine, RapportHebdo.Semaine(new DateOnly(a, m, j)));

    [Fact]
    public void Le_classeur_a_deux_onglets_et_des_lignes_de_total()
    {
        var m = Jeu();
        Assert.Equal("Rapport-S50-2026.xlsx", m.NomFichier);
        using var wb = new XLWorkbook(new MemoryStream(RapportHebdo.Excel(m, new DateTime(2026, 12, 13))));
        Assert.Equal(["Rapport global", "Affaires en cours"], wb.Worksheets.Select(w => w.Name).ToArray());
        var ws = wb.Worksheet("Rapport global");
        Assert.Equal("Rapport S50-2026", ws.Cell(1, 1).GetString());
        // Bloc du CA : titre en ligne 4, en-tête en 5, trois lignes (Ali, Sara, autres), total en 9.
        Assert.Equal("Ali", ws.Cell(6, 1).GetString());
        Assert.Equal(RapportHebdo.LibelleAutres, ws.Cell(8, 1).GetString());
        Assert.Equal("Total", ws.Cell(9, 1).GetString());
        Assert.Equal("SUM(C6:C8)", ws.Cell(9, 3).FormulaA1);
        Assert.Equal(710_000d, ws.Cell(9, 3).Value.GetNumber());
        var wa = wb.Worksheet("Affaires en cours");
        Assert.Equal("TC", wa.Cell(1, 1).GetString());
        Assert.Equal("AFF-00003-2026", wa.Cell(2, 2).GetString());
        Assert.True(wa.Cell(4, 2).IsEmpty());
    }
}
