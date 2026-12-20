using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.Modules.Facturation.Pdf;
using Progix.Modules.Synthese.Application;
using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Synthese;

/// <summary>Synthèse (décidée le 2026-12-17) : calculs des états, droits et impression de chaque état.</summary>
public class SyntheseTests
{
    private static readonly DateOnly Jour = new(2026, 12, 17);
    private static readonly Guid Client = Guid.NewGuid(), Projet = Guid.NewGuid();

    private static FactureSynthese Facture(decimal ttc, decimal regle, DateOnly date, DateOnly echeance, decimal effets = 0, params AvoirSynthese[] avoirs) =>
        new(Guid.NewGuid(), $"FAC-{ttc}", Entites.Apt, Projet, "APT-2026-00001", Client, "Client SARL", date, echeance, ttc / 1.2m, ttc, regle, effets, avoirs);

    private static BonSynthese Bon(decimal ht, Guid? facture, params Guid[] dalles) =>
        new(Guid.NewGuid(), $"BL-{ht}", Entites.Apt, Projet, Client, Jour.AddDays(-10), 100, facture, dalles, ht, ht * 1.2m);

    [Fact]
    public void Un_projet_est_non_livre_tant_qu_une_dalle_commandee_n_est_sur_aucun_bon()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var commande = new CommandeProjet(Projet, 30000, 36000, DateTime.UtcNow, new Dictionary<Guid, decimal> { [a] = 100, [b] = 100, [c] = 100 });

        var n = Calculs.NonLivre(commande, [Bon(10000, null, a)]);
        Assert.NotNull(n);
        Assert.Equal((3, 1, 2), (n!.DallesCommandees, n.DallesLivrees, n.DallesRestantes));
        Assert.Equal(20000, n.ResteHT);

        // Rien livré : tout reste à livrer.
        Assert.Equal(30000, Calculs.NonLivre(commande, [])!.ResteHT);
        // Toutes les dalles livrées (sur plusieurs bons), ou aucune commande : le projet n'est pas « non livré ».
        Assert.Null(Calculs.NonLivre(commande, [Bon(10000, null, a, b), Bon(10000, Guid.NewGuid(), c)]));
        Assert.Null(Calculs.NonLivre(null, []));
        // Un livré au-delà du commandé ne rend pas le reste négatif.
        Assert.Equal(0, Calculs.NonLivre(commande, [Bon(40000, null, a, b)])!.ResteHT);
    }

    [Fact]
    public void Les_livres_non_factures_sont_les_bons_sans_facture_et_les_non_reglees_les_factures_au_reste_positif()
    {
        var bons = Calculs.LivresNonFactures([Bon(1000, null), Bon(2000, Guid.NewGuid())]);
        Assert.Equal(1000, Assert.Single(bons).MontantHT);

        var factures = new[]
        {
            Facture(5000, 0, Jour.AddDays(-60), Jour.AddDays(-30), effets: 1000),
            Facture(800, 0, Jour.AddDays(-5), Jour.AddDays(25)),
            Facture(600, 600, Jour.AddDays(-5), Jour.AddDays(25)),
            // Annulée par un avoir total : ni due ni « non réglée ».
            Facture(900, 0, Jour.AddDays(-5), Jour.AddDays(25), 0, new AvoirSynthese("AV-1", Jour, 750, 900, true, false)),
            // Avoir partiel : il réduit le reste.
            Facture(1000, 0, Jour.AddDays(-5), Jour.AddDays(25), 0, new AvoirSynthese("AV-2", Jour, 250, 300, false, false), new AvoirSynthese("AV-3", Jour, 100, 120, false, true)),
        };
        var toutes = Calculs.NonReglees(factures, Jour);
        Assert.Equal(3, toutes.Count);
        Assert.Equal(700, toutes.Single(f => f.TotalTTC == 1000).Reste);
        var echue = Assert.Single(Calculs.NonReglees(factures, Jour, "echues"));
        Assert.Equal(5000, echue.Reste);
        Assert.Equal(1000, echue.EffetsEnAttente);
        Assert.Equal(30, Calculs.Retard(echue.Echeance, Jour));
        Assert.Equal(2, Calculs.NonReglees(factures, Jour, "non_echues").Count);
        Assert.Equal(0, Calculs.Retard(Jour, Jour));
        Assert.Equal(0, Calculs.Retard(null, Jour));
        Assert.Equal("Annulée", Calculs.Statut(factures[3], Jour));
        Assert.Equal("Payée", Calculs.Statut(factures[2], Jour));
        Assert.Equal("En retard", Calculs.Statut(factures[0], Jour));
    }

    [Fact]
    public void Les_factures_non_soldees_incluent_les_trop_percus_et_excluent_les_soldes_nuls_sans_changer_les_non_reglees()
    {
        var factures = new[]
        {
            Facture(1000, 400, Jour.AddDays(-5), Jour.AddDays(25)),
            Facture(800, 800, Jour.AddDays(-5), Jour.AddDays(25)),
            Facture(500, 650, Jour.AddDays(-5), Jour.AddDays(-2)),
            Facture(900, 0, Jour.AddDays(-5), Jour.AddDays(25), 0, new AvoirSynthese("AV-1", Jour, 750, 900, true, false)),
        };
        var liste = CalculsListes.NonSoldees(factures, Jour);
        Assert.Equal(2, liste.Count);
        Assert.Contains(liste, f => f.Reste == -150);
        Assert.DoesNotContain(liste, f => f.Reste == 0);
        Assert.Equal(-150, Assert.Single(CalculsListes.NonSoldees(factures, Jour, "echues")).Reste);
        Assert.Equal(600, Assert.Single(CalculsListes.NonSoldees(factures, Jour, "non_echues")).Reste);
        // Les autres états gardent la règle du solde positif.
        Assert.Equal(600, Assert.Single(Calculs.NonReglees(factures, Jour)).Reste);
    }

    [Fact]
    public void Le_reste_du_est_le_commande_moins_les_avoirs_moins_l_encaisse_sans_les_effets_non_echus()
    {
        Assert.Equal(6000, Calculs.ResteDu(12000, 1000, 5000));
        var facture = new Facture { ProjetId = Projet, TotalTTC = 12000, Echeance = Jour.AddDays(30) };
        facture.Avoirs.Add(new Avoir { TotalTTC = 1000 });
        facture.Avoirs.Add(new Avoir { TotalTTC = 500, Annule = true });
        var encaissements = new List<Encaissement>
        {
            new() { ProjetId = Projet, Mode = ModesPaiement.Virement, Montant = 5000 },
            // Effet non échu : dû, montré à part ; remboursement : déduit de l'encaissé ; règlement annulé : ignoré.
            new() { ProjetId = Projet, Mode = ModesPaiement.Effet, Montant = 2000, EcheanceEffet = Jour.AddDays(10) },
            new() { ProjetId = Projet, Mode = ModesPaiement.Virement, Montant = 300, Remboursement = true },
            new() { ProjetId = Projet, Mode = ModesPaiement.Cheque, Montant = 900, Annule = true },
        };
        Imputation.Imputer([facture], encaissements, Jour);
        var s = SituationFinanciere.Calculer(Projet, 15000, [facture], encaissements, Jour);
        Assert.Equal(12000, s.FactureTTC);
        Assert.Equal(1000, s.AvoirsTTC);
        Assert.Equal(4700, s.EncaisseTTC);
        Assert.Equal(2000, s.EffetsEnAttente);
        Assert.Equal(15000 - 1000 - 4700, s.ResteDu);
        Assert.Equal(3000, s.ResteAFacturer);

        // Règlement vu par la synthèse : un effet non échu est « en attente », un remboursement compte en négatif.
        var effet = new ReglementSynthese(Guid.NewGuid(), Entites.Apt, Projet, "P", Client, "C", Jour, "effet", 2000, null, null, Jour.AddDays(10), null, false, false, false, null, null);
        Assert.True(effet.EnAttente(Jour));
        Assert.False(effet.EnAttente(Jour.AddDays(10)));
        Assert.Equal(-300, (effet with { Mode = "virement", Montant = 300, Remboursement = true }).Signe);
    }

    [Fact]
    public void Taux_de_transformation_avancement_et_tranches_de_la_balance()
    {
        Assert.Equal(50, Calculs.TauxTransformation(["brouillon", "envoye", "valide", "remplace", "annule", "valide"]));
        Assert.Null(Calculs.TauxTransformation(["brouillon", "remplace"]));
        Assert.Equal(50, Calculs.Avancement([new DalleSynthese(Guid.NewGuid(), "A", "", 100, 11, 11, null), new DalleSynthese(Guid.NewGuid(), "B", "", 100, 0, 11, "Plans")]));
        Assert.Null(Calculs.Avancement([]));
        Assert.Equal(0, Calculs.Tranche(0));
        Assert.Equal(0, Calculs.Tranche(19));
        Assert.Equal(1, Calculs.Tranche(20));
        Assert.Equal(3, Calculs.Tranche(60));
        Assert.Equal(5, Calculs.Tranche(179));
        Assert.Equal(6, Calculs.Tranche(400));
        Assert.Equal(15, Calculs.Age(Jour.AddDays(-15), Jour));
        Assert.Equal(0, Calculs.Age(Jour.AddDays(3), Jour));
    }

    private static ClaimsPrincipal Personne(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "test"));

    [Fact]
    public async Task La_synthese_est_reservee_au_directeur_au_chef_de_projet_et_au_responsable_administratif()
    {
        Assert.Equal([Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif], Policies.RolesSynthese);
        // Même règle que l'enregistrement de la politique (module Identity) : le rôle, ou le rôle de référence d'une fonction créée.
        var services = new ServiceCollection().AddLogging().AddAuthorizationBuilder()
            .AddPolicy(Policies.Synthese, p => p.RequireRole(Policies.RolesSynthese)).Services.BuildServiceProvider();
        var autorisation = services.GetRequiredService<IAuthorizationService>();
        foreach (var r in Roles.All)
        {
            var permis = (await autorisation.AuthorizeAsync(Personne(r.Code), Policies.Synthese)).Succeeded;
            Assert.Equal(Policies.RolesSynthese.Contains(r.Code), permis);
        }
    }

    [Fact]
    public void Le_tri_ordonne_la_section_par_colonne()
    {
        var s = new SectionEtat(null, [new ColonneEtat("nom", "Nom"), new ColonneEtat("montant", "Montant", TypesColonne.Montant)],
        [
            new LigneEtat(new Dictionary<string, object?> { ["nom"] = "béton", ["montant"] = 30m }),
            new LigneEtat(new Dictionary<string, object?> { ["nom"] = "Acier", ["montant"] = 100m }),
            new LigneEtat(new Dictionary<string, object?> { ["nom"] = "câble", ["montant"] = null }),
        ]);
        Assert.Equal(["Acier", "béton", "câble"], Constructeur.Trier(s, "nom", false).Lignes.Select(l => (string)l.Valeurs["nom"]!));
        Assert.Equal([100m, 30m, null], Constructeur.Trier(s, "montant", true).Lignes.Select(l => (decimal?)l.Valeurs["montant"]));
        Assert.Empty(s.Totaux);
    }

    /// <summary>Chaque état du catalogue s'imprime (présentation de l'ancien logiciel, 2026-12-20) et s'exporte, avec ou sans sous-totaux.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chaque_etat_s_imprime_et_s_exporte(bool sousTotaux)
    {
        var dossier = Environment.GetEnvironmentVariable("PROGIX_APERCUS_PDF");
        foreach (var def in CatalogueEtats.Tous)
        {
            var colonnes = new[]
            {
                new ColonneEtat("client", "Client", TypesColonne.Texte, 2.6), new ColonneEtat("code", "Projet", TypesColonne.Texte, 1.6),
                new ColonneEtat("entite", "Société", TypesColonne.Entite, 0.9), new ColonneEtat("date", "Date", TypesColonne.Date),
                new ColonneEtat("retard", "Retard", TypesColonne.Jours, 0.8), new ColonneEtat("taux", "Avancement", TypesColonne.Pourcentage),
                new ColonneEtat("surface", "Surface (m²)", TypesColonne.Surface, 1.2, true), new ColonneEtat("montant", "Montant", TypesColonne.Montant, 1.5, true),
            };
            var lignes = Enumerable.Range(1, 45).Select(i => new LigneEtat(new Dictionary<string, object?>
            {
                ["code"] = $"APT-2026-{i:00000}", ["client"] = $"Client numéro {i % 4} SARL", ["entite"] = i % 2 == 0 ? Entites.Apt : Entites.Bbr, ["date"] = Jour.AddDays(-i),
                ["retard"] = i, ["taux"] = 12.5m, ["surface"] = 250.5m * i, ["montant"] = 12345.67m * i,
            })).ToList();
            var section = new SectionEtat(null, colonnes, lignes);
            if (sousTotaux) section = Groupage.SousTotaux(section, "client");
            var etat = new EtatSynthese(def.Code, def.Titre, def.Theme, null, ["Société : les deux sociétés", "Client : ", "Date du : 01/01/2026   Au : 17/12/2026"], def.Paysage,
                [new IndicateurEtat("Reste dû", TypesColonne.Montant, 123456.78m), new IndicateurEtat("Projets", TypesColonne.Entier, 45),
                 new IndicateurEtat("Avancement", TypesColonne.Pourcentage, 42.5m), new IndicateurEtat("Délai", TypesColonne.Jours, null)],
                [section, new SectionEtat("Vide", colonnes, [], "Aucune ligne.")], def.Statistique);
            var imprime = Exports.VersPdf(etat, "Directeur Test");
            // Les états de la liste s'impriment sans indicateurs, comme dans l'ancien logiciel.
            Assert.Equal(def.Theme == CatalogueEtats.PartieListe, imprime.Indicateurs.Count == 0);
            Assert.Equal(sousTotaux ? 4 : 0, imprime.Sections[0].SousTotaux?.Count ?? 0);
            Assert.Equal("Total (45 lignes)", imprime.Sections[0].Total![0]);
            var pdf = EtatsPdf.Generer(imprime);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            Assert.True(pdf.Length > 3000, def.Code);
            var xlsx = Exports.Excel(etat);
            Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(xlsx, 0, 2));
            if (!string.IsNullOrEmpty(dossier)) File.WriteAllBytes(Path.Combine(dossier, $"etat-{def.Code}{(sousTotaux ? "-groupe" : "")}.pdf"), pdf);
        }
    }
}
