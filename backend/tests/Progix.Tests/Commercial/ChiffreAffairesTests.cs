using System.Security.Claims;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>
/// CA commercial HT et statistiques (lot 9a) : décades, attribution D2 (affaire, projet, titulaire à la date, « Non affecté »), somme par commercial
/// égale au total, avoirs à leur date, chiffres du technico-commercial, suivi réalisé et prévu, lecture du CA historique (D9), formules d'Accroch'.
/// </summary>
public class ChiffreAffairesTests
{
    private static readonly Guid Client = Guid.NewGuid(), AutreClient = Guid.NewGuid(), Projet = Guid.NewGuid(), Commande = Guid.NewGuid(), Devis = Guid.NewGuid();
    private static readonly Guid Tc1 = Guid.NewGuid(), Tc2 = Guid.NewGuid(), Tc3 = Guid.NewGuid();

    private static LigneChiffreAffaires Ligne(decimal montant, DateOnly date, Guid? client = null, Guid? projet = null, Guid? commande = null,
        string entite = Entites.Bbr, string type = TypesPiece.Facture, string activite = "post_tension") =>
        new(commande is null ? SourcesPieces.Projets : SourcesPieces.Negoce, type, Guid.NewGuid(), "FAC-00001-2026", entite, client ?? Client, projet, commande,
            activite, date, montant, montant * 1.2m);

    private static ProjetResume ProjetDe(Guid id, Guid? commercial) =>
        new(id, "P-1", "Résidence", Entites.Bbr, Client, "immeuble", false, [], CommercialId: commercial, CommercialNom: commercial is null ? null : "Commercial du projet");

    private static HistoriquePortefeuille Titulaire(Guid commercial, DateOnly du, DateOnly? au = null, string entite = Entites.Bbr) =>
        new() { CommercialId = commercial, CommercialNom = "Titulaire", Du = du, Au = au, Entite = entite };

    private static ContexteAttribution Contexte(
        IEnumerable<((string, Guid), AffaireAttribuable)>? affaires = null, IReadOnlyDictionary<Guid, Guid>? devis = null, IReadOnlyDictionary<Guid, Guid>? projetsCommandes = null,
        IEnumerable<ProjetResume>? projets = null, IEnumerable<HistoriquePortefeuille>? titulaires = null) =>
        new((affaires ?? []).ToDictionary(x => x.Item1, x => x.Item2), devis ?? new Dictionary<Guid, Guid>(), projetsCommandes ?? new Dictionary<Guid, Guid>(),
            (projets ?? []).ToDictionary(p => p.Id),
            new Dictionary<Guid, IReadOnlyList<HistoriquePortefeuille>> { [Client] = (titulaires ?? []).ToList() });

    private static AffaireAttribuable Affaire(Guid commercial, string entite = Entites.Bbr, Guid? client = null) =>
        new(Guid.NewGuid(), "AFF-00001-2026", commercial, "Commercial de l'affaire", client ?? Client, entite);

    private static readonly DateOnly Jour = new(2026, 12, 13);

    // ----- décades (D1)

    [Theory]
    [InlineData(1, 1), InlineData(10, 1), InlineData(11, 2), InlineData(20, 2), InlineData(21, 3), InlineData(31, 3)]
    public void La_decade_va_des_jours_1_a_10_11_a_20_et_21_a_la_fin(int jour, int decade) =>
        Assert.Equal(decade, ChiffreAffaires.Decade(new DateOnly(2026, 12, jour)));

    // ----- attribution (D2)

    [Fact]
    public void L_affaire_liee_au_projet_prime_sur_le_commercial_du_projet_et_le_titulaire()
    {
        var c = Contexte(affaires: [((TypesPiece.Projet, Projet), Affaire(Tc1))], projets: [ProjetDe(Projet, Tc2)], titulaires: [Titulaire(Tc3, Jour.AddDays(-30))]);
        var l = ChiffreAffaires.Attribuer(Ligne(1000, Jour, projet: Projet), c);
        Assert.Equal((Tc1, OriginesAttribution.Affaire), (l.CommercialId, l.Origine));
        Assert.NotNull(l.AffaireId);
    }

    [Fact]
    public void Une_affaire_d_une_autre_societe_ou_d_un_autre_client_n_attribue_pas_la_ligne()
    {
        var autreSociete = Contexte(affaires: [((TypesPiece.Projet, Projet), Affaire(Tc1, Entites.Apt))], projets: [ProjetDe(Projet, Tc2)]);
        Assert.Equal((Tc2, OriginesAttribution.Projet), Attribution(autreSociete, Ligne(1000, Jour, projet: Projet)));
        var autreClient = Contexte(affaires: [((TypesPiece.Projet, Projet), Affaire(Tc1, client: AutreClient))], projets: [ProjetDe(Projet, Tc2)]);
        Assert.Equal((Tc2, OriginesAttribution.Projet), Attribution(autreClient, Ligne(1000, Jour, projet: Projet)));
    }

    private static (Guid?, string) Attribution(ContexteAttribution c, LigneChiffreAffaires l)
    {
        var a = ChiffreAffaires.Attribuer(l, c);
        return (a.CommercialId, a.Origine);
    }

    [Fact]
    public void Une_vente_directe_s_attribue_par_l_affaire_de_sa_commande_ou_du_devis_d_origine()
    {
        var parCommande = Contexte(affaires: [((TypesPiece.CommandeVente, Commande), Affaire(Tc1))]);
        Assert.Equal((Tc1, OriginesAttribution.Affaire), Attribution(parCommande, Ligne(500, Jour, commande: Commande, activite: "vente_directe")));
        var parDevis = Contexte(affaires: [((TypesPiece.DevisVente, Devis), Affaire(Tc2))], devis: new Dictionary<Guid, Guid> { [Commande] = Devis });
        Assert.Equal((Tc2, OriginesAttribution.Affaire), Attribution(parDevis, Ligne(500, Jour, commande: Commande, activite: "vente_directe")));
        // Sans affaire, le projet de la commande donne son commercial.
        var parProjet = Contexte(projetsCommandes: new Dictionary<Guid, Guid> { [Commande] = Projet }, projets: [ProjetDe(Projet, Tc3)]);
        Assert.Equal((Tc3, OriginesAttribution.Projet), Attribution(parProjet, Ligne(500, Jour, commande: Commande)));
    }

    [Fact]
    public void Sans_affaire_ni_commercial_de_projet_le_titulaire_a_la_date_de_la_piece_est_retenu()
    {
        // Tc1 jusqu'au 30 novembre, Tc2 ensuite ; un titulaire chez APT ne compte pas pour une pièce BECOMAR.
        var c = Contexte(projets: [ProjetDe(Projet, null)], titulaires:
        [
            Titulaire(Tc1, new DateOnly(2026, 1, 1), new DateOnly(2026, 11, 30)), Titulaire(Tc2, new DateOnly(2026, 12, 1)),
            Titulaire(Tc3, new DateOnly(2025, 1, 1), entite: Entites.Apt),
        ]);
        Assert.Equal((Tc1, OriginesAttribution.Titulaire), Attribution(c, Ligne(100, new DateOnly(2026, 11, 30), projet: Projet)));
        Assert.Equal((Tc2, OriginesAttribution.Titulaire), Attribution(c, Ligne(100, new DateOnly(2026, 12, 1), projet: Projet)));
        Assert.Equal((Tc3, OriginesAttribution.Titulaire), Attribution(c, Ligne(100, Jour, entite: Entites.Apt)));
        // Avant toute affectation : « Non affecté ».
        Assert.Equal(((Guid?)null, OriginesAttribution.NonAffecte), Attribution(c, Ligne(100, new DateOnly(2025, 6, 1), projet: Projet)));
        Assert.Equal(((Guid?)null, OriginesAttribution.NonAffecte), Attribution(ContexteAttribution.Vide, Ligne(100, Jour)));
    }

    [Fact]
    public void La_somme_par_commercial_avec_non_affecte_egale_le_total_et_l_avoir_vient_en_deduction_a_sa_date()
    {
        var c = Contexte(affaires: [((TypesPiece.Projet, Projet), Affaire(Tc1))], titulaires: [Titulaire(Tc2, Jour.AddDays(-60))]);
        var lignes = new[]
        {
            Ligne(10_000, Jour.AddDays(-20), projet: Projet),
            Ligne(-1_500, Jour, projet: Projet, type: TypesPiece.Avoir),
            Ligne(4_000, Jour),
            Ligne(2_500, Jour, client: AutreClient),
        }.Select(l => ChiffreAffaires.Attribuer(l, c)).ToList();
        var totaux = ChiffreAffaires.ParCommercial(lignes, new Dictionary<Guid, string> { [Tc1] = "Omar Bennani" });
        Assert.Equal(lignes.Sum(l => l.Montant), totaux.Sum(t => t.Montant));
        Assert.Equal(15_000m, totaux.Sum(t => t.Montant));
        Assert.Equal(("Omar Bennani", 8_500m), (totaux.Single(t => t.CommercialId == Tc1).Nom, totaux.Single(t => t.CommercialId == Tc1).Montant));
        Assert.Equal(4_000m, totaux.Single(t => t.CommercialId == Tc2).Montant);
        var nonAffecte = totaux[^1];
        Assert.Equal(((Guid?)null, ChiffreAffaires.LibelleNonAffecte, 2_500m), (nonAffecte.CommercialId, nonAffecte.Nom, nonAffecte.Montant));
        // Avoir à sa date (D1) : il pèse sur la décade de sa propre date.
        Assert.Equal(-1_500m, lignes.Where(l => l.Ligne.Date == Jour && l.Decade == 2 && l.CommercialId == Tc1).Sum(l => l.Montant));
    }

    [Fact]
    public void Le_technico_commercial_ne_voit_que_son_CA_et_un_compte_limite_que_sa_societe()
    {
        var c = Contexte(titulaires: [Titulaire(Tc1, Jour.AddDays(-60)), Titulaire(Tc2, Jour.AddDays(-60), entite: Entites.Apt)]);
        var lignes = new[] { Ligne(100, Jour), Ligne(200, Jour, entite: Entites.Apt), Ligne(300, Jour, client: AutreClient) }
            .Select(l => ChiffreAffaires.Attribuer(l, c)).ToList();
        var tc = Utilisateur(Tc1, perimetre: true, entite: Entites.Bbr);
        Assert.Equal(100m, ChiffreAffaires.Visibles(lignes, tc).Sum(l => l.Montant));
        var direction = Utilisateur(Guid.NewGuid(), perimetre: false, entite: null);
        Assert.Equal(600m, ChiffreAffaires.Visibles(lignes, direction).Sum(l => l.Montant));
        var limiteeApt = Utilisateur(Guid.NewGuid(), perimetre: false, entite: Entites.Apt);
        Assert.Equal(200m, ChiffreAffaires.Visibles(lignes, limiteeApt).Sum(l => l.Montant));
    }

    private static ClaimsPrincipal Utilisateur(Guid id, bool perimetre, string? entite)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, id.ToString()), new(ClaimTypes.Name, "Test") };
        if (perimetre) claims.Add(new Claim(Droits.ClaimPerimetre, "1"));
        if (entite is not null) claims.Add(new Claim(Droits.ClaimEntite, entite));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    // ----- suivi réalisé et prévu par région (Accroch')

    [Fact]
    public void Le_suivi_ne_compare_pas_les_decades_a_venir_et_les_cumuls_ne_retiennent_que_le_prevu_entame()
    {
        var nord = Guid.NewGuid();
        var aujourdhui = new DateOnly(2026, 12, 13); // 2e décade entamée, 3e à venir
        var reels = new[] { new ReelRegion(nord, 12, 1, 800), new ReelRegion(nord, 12, 2, 300), new ReelRegion(nord, 11, 3, 1000) };
        var prevus = new[] { new PrevuRegion(nord, 12, 1, 1000), new PrevuRegion(nord, 12, 2, 600), new PrevuRegion(nord, 12, 3, 900), new PrevuRegion(nord, 11, 3, 500) };
        var suivi = ChiffreAffaires.Suivi(2026, 12, [(nord, "Nord")], reels, prevus, aujourdhui);

        // « Sans région » n'apparaît pas sans réalisé ; la dernière ligne est le total.
        Assert.Equal(["Nord", "Total"], suivi.Select(l => l.Nom).ToArray());
        var n = suivi[0].Cellules;
        Assert.Equal(-20m, n[0].Ecart);
        Assert.Equal(-50m, n[1].Ecart);
        Assert.True(n[2].AVenir);
        Assert.Null(n[2].Ecart);
        Assert.Equal((1100m, 1600m), (n[3].Reel, n[3].Prevu)); // le prévu de la 3e décade n'entre pas dans le cumul
        Assert.Equal((2100m, 2100m, 0m), (n[4].Reel, n[4].Prevu, n[4].Ecart!.Value));
        Assert.True(suivi[^1].Total);
        Assert.Equal(n.Select(x => x.Reel), suivi[^1].Cellules.Select(x => x.Reel));
    }

    [Fact]
    public void Le_CA_des_clients_sans_region_a_sa_ligne_sans_prevu()
    {
        var suivi = ChiffreAffaires.Suivi(2026, 12, [], [new ReelRegion(null, 12, 1, 250)], [], new DateOnly(2026, 12, 13));
        var sans = suivi.Single(l => l.Nom == ChiffreAffaires.LibelleSansRegion);
        Assert.Equal((250m, 0m), (sans.Cellules[0].Reel, sans.Cellules[0].Prevu));
        Assert.Null(sans.Cellules[0].Ecart);
    }

    // ----- lecture du CA historique (D9)

    [Theory]
    [InlineData("1 250 000,50", 1250000.50), InlineData("1250000.5", 1250000.5), InlineData("1.234.567,89 DH", 1234567.89), InlineData("1,234,567.89", 1234567.89),
     InlineData("980000", 980000), InlineData("1 000 MAD", 1000), InlineData("-15,5", -15.5)]
    public void Les_montants_se_lisent_dans_les_formats_courants(string brut, double attendu) =>
        Assert.Equal((decimal)attendu, ChiffreAffaires.LireMontant(brut));

    [Fact]
    public void Un_montant_vide_est_nul_et_un_montant_illisible_refuse()
    {
        Assert.Null(ChiffreAffaires.LireMontant("  "));
        Assert.Throws<FormatException>(() => ChiffreAffaires.LireMontant("douze"));
    }

    [Fact]
    public void Le_fichier_par_colonnes_d_annees_donne_une_ligne_par_client_et_par_annee()
    {
        var tableau = new List<string[]>
        {
            new[] { "CA par client", "", "", "" },
            new[] { "Code client", "Intitulé client", "CA 2024", "CA 2025" },
            new[] { "C001", "Atlas Béton", "1 000 000", "" },
            new[] { "", "Riad Construction", "250000,5", "0" },
            new[] { "C003", "", "abc", "100" },
        };
        var lues = ChiffreAffaires.LireHistorique(tableau, 2026);
        Assert.Equal(4, lues.Count);
        Assert.Equal(("C001", (int?)2024, (decimal?)1_000_000m, (string?)null), (lues[0].Code, lues[0].Annee, lues[0].Montant, lues[0].Erreur));
        Assert.Equal(("Riad Construction", (int?)2024, (decimal?)250_000.5m), (lues[1].Nom, lues[1].Annee, lues[1].Montant));
        Assert.Contains("illisible", lues[2].Erreur);
        Assert.Equal((5, (int?)2025, (decimal?)100m), (lues[3].Numero, lues[3].Annee, lues[3].Montant));
    }

    [Fact]
    public void Le_fichier_par_annee_et_montant_refuse_les_annees_hors_bornes_et_les_montants_negatifs()
    {
        var tableau = new List<string[]>
        {
            new[] { "Client", "Année", "Montant HT" },
            new[] { "Atlas Béton", "2023", "500000" },
            new[] { "Atlas Béton", "2031", "1" },
            new[] { "Riad", "2024", "-3" },
            new[] { "Riad", "deux mille", "3" },
        };
        var lues = ChiffreAffaires.LireHistorique(tableau, 2026);
        Assert.Null(lues[0].Erreur);
        Assert.Contains("hors bornes", lues[1].Erreur);
        Assert.Equal("Montant négatif.", lues[2].Erreur);
        Assert.Contains("Année illisible", lues[3].Erreur);
    }

    [Fact]
    public void Un_fichier_sans_colonne_de_client_ou_de_montant_est_refuse()
    {
        Assert.Throws<ChiffreAffaires.ErreurImportCa>(() => ChiffreAffaires.LireHistorique([new[] { "Société", "Ville" }, new[] { "Atlas", "Rabat" }], 2026));
        Assert.Throws<ChiffreAffaires.ErreurImportCa>(() => ChiffreAffaires.LireHistorique([new[] { "Client", "Ville" }, new[] { "Atlas", "Rabat" }], 2026));
    }

    [Theory]
    [InlineData("CA 2024", 2024), InlineData("2023", 2023), InlineData("CA HT 2022", 2022), InlineData("Chiffre d'affaires 2021", 2021)]
    [InlineData("Client", null), InlineData("CA", null), InlineData("Code 1234", null)]
    public void Une_colonne_d_annee_se_reconnait(string entete, int? annee) => Assert.Equal(annee, ChiffreAffaires.AnneeDeColonne(entete));

    // ----- formules d'Accroch'

    [Fact]
    public void L_attendu_a_date_suit_la_part_de_l_annee_ecoulee()
    {
        Assert.Equal(1m, Statistiques.Prorata(2025, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(0m, Statistiques.Prorata(2027, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));
        var milieu = Statistiques.Prorata(2026, new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Utc));
        Assert.InRange(milieu, 0.49m, 0.51m);
        Assert.Equal(600_000m, Statistiques.Attendu(1_200_000m, 0.5m));
        Assert.Equal(75m, Statistiques.Realisation(450_000m, 600_000m));
        Assert.Equal(0m, Statistiques.Realisation(450_000m, 0m));
    }

    private static AffaireStat Stat(string statut, DateOnly? cloture = null, DateOnly? etude = null, DateOnly? offre = null, string? motif = null, int annee = 2026) =>
        new(Tc1, statut, new DateTime(annee, 3, 1, 0, 0, 0, DateTimeKind.Utc), etude, offre, cloture, motif);

    [Fact]
    public void Le_taux_de_conversion_rapporte_les_affaires_gagnees_aux_cloturees_de_l_annee()
    {
        var affaires = new[]
        {
            Stat(StatutsAffaire.Accrochee, new DateOnly(2026, 4, 1)), Stat(StatutsAffaire.Concretisee, new DateOnly(2026, 5, 1)),
            Stat(StatutsAffaire.Ratee, new DateOnly(2026, 6, 1), motif: "prix"), Stat(StatutsAffaire.Accrochee, new DateOnly(2025, 12, 31)),
            Stat(StatutsAffaire.Negociation),
        };
        var c = Statistiques.ConversionDe(affaires, 2026);
        Assert.Equal((2, 1, 3), (c.Gagnees, c.Ratees, c.Cloturees));
        Assert.Equal(66.7m, c.Taux);
        Assert.Equal(1, Statistiques.EnCours(affaires));
        Assert.Equal(0m, Statistiques.ConversionDe([], 2026).Taux);
    }

    [Fact]
    public void L_entonnoir_compte_une_ratee_jusqu_a_l_etape_que_ses_dates_prouvent()
    {
        var affaires = new[]
        {
            Stat(StatutsAffaire.Contact), Stat(StatutsAffaire.EnEtude), Stat(StatutsAffaire.Concretisee),
            Stat(StatutsAffaire.Ratee, offre: new DateOnly(2026, 4, 1)), Stat(StatutsAffaire.Ratee, etude: new DateOnly(2026, 4, 1)), Stat(StatutsAffaire.Ratee),
            Stat(StatutsAffaire.Accrochee, annee: 2025),
        };
        var e = Statistiques.Entonnoir(affaires, 2026);
        Assert.Equal([6, 4, 2, 1, 1], e.Select(x => x.Nombre).ToArray());
        Assert.Null(e[0].Taux);
        Assert.Equal(66.7m, e[1].Taux);
        Assert.Equal(16.7m, e[4].Part);
    }

    [Fact]
    public void Les_motifs_comptent_les_ratees_cloturees_dans_l_annee_du_plus_frequent_au_moins_frequent()
    {
        var affaires = new[]
        {
            Stat(StatutsAffaire.Ratee, new DateOnly(2026, 2, 1), motif: "delai"), Stat(StatutsAffaire.Ratee, new DateOnly(2026, 3, 1), motif: "prix"),
            Stat(StatutsAffaire.Ratee, new DateOnly(2026, 4, 1), motif: "prix"), Stat(StatutsAffaire.Ratee, new DateOnly(2025, 4, 1), motif: "qualite"),
        };
        Assert.Equal([("prix", 2), ("delai", 1)], Statistiques.Motifs(affaires, 2026).Select(m => (m.Motif, m.Nombre)).ToArray());
    }

    [Fact]
    public void Le_CA_mensuel_range_chaque_piece_dans_son_mois()
    {
        var lignes = new[] { Ligne(100, new DateOnly(2026, 1, 5)), Ligne(-30, new DateOnly(2026, 1, 25), type: TypesPiece.Avoir), Ligne(50, new DateOnly(2026, 12, 1)), Ligne(999, new DateOnly(2025, 12, 1)) }
            .Select(l => ChiffreAffaires.Attribuer(l, ContexteAttribution.Vide));
        var mois = Statistiques.Mensuel(lignes, 2026);
        Assert.Equal((70m, 50m, 120m), (mois[0], mois[11], mois.Sum()));
    }
}
