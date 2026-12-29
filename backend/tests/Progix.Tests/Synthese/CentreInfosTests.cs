using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Progix.Modules.Facturation.Pdf;
using Progix.Modules.Synthese.Application;
using Progix.Modules.Synthese.Domain;
using Progix.Modules.Synthese.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Synthese;

/// <summary>
/// Centre d'infos (2026-12-20) : critères pris en compte par chaque état, filtres, groupages et sous-totaux, et calcul des états de la liste
/// à partir de contrats simulés (sans base de données).
/// </summary>
public class CentreInfosTests
{
    private static readonly DateOnly J = HeureMaroc.Aujourdhui;
    private static readonly Guid ClientA = Guid.NewGuid(), ClientB = Guid.NewGuid(), ComA = Guid.NewGuid(), ComB = Guid.NewGuid();
    private static readonly Guid P1 = Guid.NewGuid(), P2 = Guid.NewGuid();
    private static readonly Guid D1 = Guid.NewGuid(), D2 = Guid.NewGuid(), D3 = Guid.NewGuid(), E1 = Guid.NewGuid();
    private static readonly Guid F1 = Guid.NewGuid(), F2 = Guid.NewGuid();

    // ------------------------------------------------------------------ Contrats simulés

    private sealed class Donnees : ISyntheseProjets, ISyntheseFacturation, ISyntheseDevis, IPartenairesLookup
    {
        public List<ProjetSynthese> Projets { get; } = [];
        public List<FactureSynthese> Factures { get; } = [];
        public List<ReglementSynthese> Reglements { get; } = [];
        public List<BonSynthese> Bons { get; } = [];
        public List<DevisSynthese> Devis { get; } = [];
        public Dictionary<Guid, CommandeProjet> Commandes { get; } = [];
        public Dictionary<Guid, SituationProjet> Situations { get; } = [];
        public Dictionary<Guid, string> Noms { get; } = [];

        public Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProjetSynthese>>(Projets.Where(p => entite is null || p.Entite == entite).ToList());
        public Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SituationProjet>>(projetIds.Where(Situations.ContainsKey).Select(i => Situations[i]).ToList());
        public Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<FactureSynthese>>(Factures.Where(f => entite is null || f.Entite == entite).ToList());
        public Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReglementSynthese>>(Reglements.Where(r => r.Date >= du && r.Date <= au && (entite is null || r.Entite == entite)).ToList());
        public Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<BonSynthese>>(Bons.Where(b => entite is null || b.Entite == entite).ToList());
        public Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DepenseSynthese>>([]);
        public Task<IReadOnlyList<DevisSynthese>> DevisAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DevisSynthese>>(Devis.Where(d => projetIds.Contains(d.ProjetId)).ToList());
        public Task<IReadOnlyDictionary<Guid, CommandeProjet>> CommandesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, CommandeProjet>>(Commandes.Where(c => projetIds.Contains(c.Key)).ToDictionary());
        public Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(ids.Where(Noms.ContainsKey).Distinct().ToDictionary(i => i, i => Noms[i]));
        public Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, PartenaireFiche>> FichesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> SupprimesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PartenaireLegal?> LegalAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, PartenaireIdentite>> IdentitesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static LigneBonSynthese LB(Guid dalle, string reference, string emplacement, decimal surface, decimal prix) =>
        new(dalle, reference, emplacement, surface, prix, surface * prix);

    /// <summary>
    /// Deux clients. P1 (APT, Alpha BTP, commercial ADMIN) : dalles D1 (100 m²), D2 (50 m²), D3 (80 m²) commandées à 100 DH/m² ; BL1 (D1, D2) facturé par F1
    /// (15 000 HT, 18 000 TTC), réglé 10 000 par virement, 3 000 en effet non échu, un chèque de 500 retourné impayé ; D3 non livrée.
    /// P2 (BBR, Beta Immo, commercial BECOMAR) : E1 (200 m² à 50 DH) livrée par BL3 non facturé ; facture d'acompte F2 (2 400 TTC) réglée par chèque,
    /// avoir partiel de 120 TTC, remboursement de 100.
    /// </summary>
    private static Donnees Jeu()
    {
        var d = new Donnees();
        d.Noms[ClientA] = "Alpha BTP"; d.Noms[ClientB] = "Beta Immo";
        d.Projets.Add(new ProjetSynthese(P1, "APT-2026-00001", "Résidence Nouaceur", Entites.Apt, ClientA, "realisation", "En réalisation", null, "Nouaceur", ComA, "ADMIN",
            J.AddDays(-90), false,
            [new DalleSynthese(D1, "D1", "Plancher haut RDC", 100, 5, 11, "Coulage"), new DalleSynthese(D2, "D2", "Plancher haut sous-sol", 50, 11, 11, null),
             new DalleSynthese(D3, "D3", "Plancher haut R+1", 80, 0, 11, "Plans")]));
        d.Projets.Add(new ProjetSynthese(P2, "BBR-2026-00001", "Villa Skhirat", Entites.Bbr, ClientB, "etude", "En étude", null, "Skhirat", ComB, "BECOMAR",
            J.AddDays(-40), false, [new DalleSynthese(E1, "E1", "Plancher haut RDC", 200, 2, 11, "Coffrage")]));
        d.Commandes[P1] = new CommandeProjet(P1, 23000, 27600, DateTime.UtcNow.AddDays(-80), new Dictionary<Guid, decimal> { [D1] = 100, [D2] = 100, [D3] = 100 });
        d.Commandes[P2] = new CommandeProjet(P2, 10000, 12000, DateTime.UtcNow.AddDays(-30), new Dictionary<Guid, decimal> { [E1] = 50 });
        d.Bons.Add(new BonSynthese(Guid.NewGuid(), "BL-00001-2026", Entites.Apt, P1, ClientA, J.AddDays(-30), 150, F1, [D1, D2], 15000, 18000,
            [LB(D1, "D1", "Plancher haut RDC", 100, 100), LB(D2, "D2", "Plancher haut sous-sol", 50, 100)]));
        d.Bons.Add(new BonSynthese(Guid.NewGuid(), "BL-00002-2026", Entites.Bbr, P2, ClientB, J.AddDays(-5), 200, null, [E1], 10000, 12000,
            [LB(E1, "E1", "Plancher haut RDC", 200, 50)]));
        d.Factures.Add(new FactureSynthese(F1, "FAC-00001-2026", Entites.Apt, P1, "APT-2026-00001", ClientA, "Alpha BTP", J.AddDays(-28), J.AddDays(2), 15000, 18000,
            10000, 3000, [], 20, [new LigneFactureSynthese(D1, "D1 · Plancher haut RDC", 100, 100, 10000), new LigneFactureSynthese(D2, "D2 · Plancher haut sous-sol", 50, 100, 5000)]));
        d.Factures.Add(new FactureSynthese(F2, "FAC-00001-2026-B", Entites.Bbr, P2, "BBR-2026-00001", ClientB, "Beta Immo", J.AddDays(-25), J.AddDays(5), 2000, 2400,
            2400, 0, [new AvoirSynthese("AV-00001-2026", J.AddDays(-4), 100, 120, false, false), new AvoirSynthese("AV-00002-2026", J.AddDays(-3), 50, 60, false, true)], 20,
            [new LigneFactureSynthese(null, "Acompte 20 %", null, null, 2000)]));
        ReglementSynthese R(Guid projet, Guid client, string entite, int jours, string mode, decimal montant, Guid[] dalles, bool remboursement = false,
            bool annule = false, bool retourne = false, DateOnly? echeance = null, string? recu = null) =>
            new(Guid.NewGuid(), entite, projet, "", client, "", J.AddDays(jours), mode, montant, $"REF{montant}", "Banque", echeance, recu, remboursement, annule, retourne,
                retourne ? J.AddDays(jours + 2) : null, null, null, dalles);
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -20, "virement", 10000, [D1], recu: "REC-1"));
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -10, "effet", 3000, [D2], echeance: J.AddDays(30), recu: "REC-2"));
        d.Reglements.Add(R(P2, ClientB, Entites.Bbr, -3, "cheque", 2400, [E1], recu: "REC-3"));
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -15, "cheque", 500, [D3], annule: true, retourne: true));
        d.Reglements.Add(R(P2, ClientB, Entites.Bbr, -1, "virement", 100, [E1], remboursement: true));
        d.Devis.Add(new DevisSynthese(Guid.NewGuid(), "DEV-1", 1, null, Entites.Apt, P1, "valide", J.AddDays(-85), DateTime.UtcNow.AddDays(-84), DateTime.UtcNow.AddDays(-80),
            null, 23000, 27600, "ADMIN", 230));
        d.Devis.Add(new DevisSynthese(Guid.NewGuid(), "DEV-2", 1, null, Entites.Apt, P1, "envoye", J.AddDays(-10), DateTime.UtcNow.AddDays(-9), null, null, 5000, 6000, "ADMIN", 40));
        d.Devis.Add(new DevisSynthese(Guid.NewGuid(), "DEV-3", 2, null, Entites.Bbr, P2, "valide", J.AddDays(-35), DateTime.UtcNow.AddDays(-34), DateTime.UtcNow.AddDays(-30),
            null, 10000, 12000, "BECOMAR", 200));
        d.Devis.Add(new DevisSynthese(Guid.NewGuid(), "DEV-3", 1, null, Entites.Bbr, P2, "remplace", J.AddDays(-38), null, null, null, 9000, 10800, "BECOMAR", 200));
        d.Situations[P1] = new SituationProjet(P1, 27600, 18000, 0, 10000, 3000, 8000);
        d.Situations[P2] = new SituationProjet(P2, 12000, 2400, 120, 2300, 0, 0);
        return d;
    }

    private static Task<EtatSynthese> Etat(string code, FiltresEtat? f = null, Donnees? d = null)
    {
        d ??= Jeu();
        var c = new Constructeur(new Sources(d, d, d, d));
        return c.ConstruireAsync(CatalogueEtats.Trouver(code)!, f ?? new FiltresEtat(), CancellationToken.None);
    }

    private static List<LigneEtat> Lignes(EtatSynthese e, int section = 0) => e.Sections[section].Lignes.Where(l => l.Ordinaire).ToList();
    private static object? V(LigneEtat l, string cle) => l.Valeurs.GetValueOrDefault(cle);

    // ------------------------------------------------------------------ Catalogue et critères

    [Fact]
    public void Le_catalogue_suit_l_ancien_logiciel_et_chaque_etat_declare_ses_criteres()
    {
        var liste = CatalogueEtats.Tous.Where(e => e.Theme == CatalogueEtats.PartieListe).Select(e => e.Titre).ToList();
        Assert.Equal(
        [
            "Liste des projets", "Liste des factures", "État des factures / règlements", "Liste des factures non soldées", "Liste des règlements",
            "Liste des produits livrés", "Liste des BL", "Liste des BL non facturés", "Liste des BL facturés non réglés", "Liste des devis",
            "Détail règlements / factures", "Liste des avoirs", "Liste des commandés non soldés", "Liste des produits facturés", "Relevé clients",
        ], liste);
        Assert.Equal(26, CatalogueEtats.Tous.Count);
        Assert.Equal(CatalogueEtats.Tous.Count, CatalogueEtats.Tous.Select(e => e.Code).Distinct().Count());
        foreach (var e in CatalogueEtats.Tous)
        {
            Assert.All(e.Criteres, c => Assert.Contains(c, Criteres.Tous));
            // Un critère sans donnée dans PROGIX (camion, date de remise...) n'est jamais pris en compte.
            Assert.DoesNotContain(e.Criteres, c => Criteres.SansDonnee.Contains(c));
            if (e.Requis is not null) Assert.Contains(e.Requis, e.Criteres);
            Assert.False(e.Prend(Criteres.Periode) && e.Theme == CatalogueEtats.PartieListe && e.Periode is null && e.Code != "factures-reglements", e.Code);
        }
        // Les critères en rouge de l'ancien logiciel pour les factures non soldées : date, client, commercial, montant solde.
        var nonSoldees = CatalogueEtats.Trouver("factures-non-soldees")!;
        Assert.True(new[] { Criteres.Periode, Criteres.Client, Criteres.Commercial, Criteres.Solde }.All(nonSoldees.Prend));
        var livres = CatalogueEtats.Trouver("produits-livres")!;
        Assert.True(new[] { Criteres.Livraison, Criteres.Produit, Criteres.TriLivraison, Criteres.Groupage, Criteres.GroupeProduit }.All(livres.Prend));
        Assert.False(livres.Prend(Criteres.Solde));
        // Les anciens codes de la synthèse mènent à leur nouvel état.
        Assert.Equal("liste-projets", CatalogueEtats.Trouver("projets")!.Code);
        Assert.Equal("commandes-non-soldees", CatalogueEtats.Trouver("carnet")!.Code);
        Assert.Null(CatalogueEtats.Trouver("inconnu"));
    }

    [Fact]
    public void Seuls_les_criteres_de_l_etat_sont_pris_en_compte()
    {
        var f = new FiltresEtat(J.AddDays(-5), J, Entites.Apt, ClientA, P1, ComA, "echues")
        {
            LivDu = J.AddDays(-10), Solde = 50, Produit = "RDC", Facture = "FAC", Tva = 20, Confirme = true, Mode = "cheque", EtatReglement = "annule",
            Detail = true, TriLivraison = true, Groupage = true, GroupeProduit = true, AvecSurface = true,
        };
        var r = f.Restreindre(CatalogueEtats.Trouver("factures-non-soldees")!);
        Assert.Equal((J.AddDays(-5), (DateOnly?)J, Entites.Apt, (Guid?)ClientA, "echues"), (r.Du!.Value, r.Au, r.Entite, r.Client, r.Choix));
        Assert.Equal((50m, "FAC", 20m, true), (r.Solde!.Value, r.Facture, r.Tva!.Value, r.Groupage));
        Assert.Null(r.LivDu); Assert.Null(r.Produit); Assert.Null(r.Confirme); Assert.Null(r.Mode); Assert.Null(r.EtatReglement);
        Assert.False(r.Detail || r.TriLivraison || r.GroupeProduit || r.AvecSurface);

        var l = f.Restreindre(CatalogueEtats.Trouver("produits-livres")!);
        Assert.Null(l.Du); Assert.Null(l.Solde); Assert.Null(l.Choix); Assert.Null(l.Facture);
        Assert.Equal(("RDC", true, true), (l.Produit, l.TriLivraison, l.GroupeProduit));
    }

    [Fact]
    public void Les_criteres_se_lisent_dans_l_adresse()
    {
        var q = new QueryCollection(new Dictionary<string, StringValues>
        {
            ["du"] = "2026-01-01", ["livAu"] = "2026-12-31", ["solde"] = "1 000,50", ["tva"] = "20", ["confirme"] = "non", ["mode"] = "effet",
            ["etatRgl"] = "retourne", ["detail"] = "1", ["triLiv"] = "1", ["groupage"] = "1", ["parProduit"] = "1", ["surface"] = "1",
            ["produit"] = " sous-sol ", ["facture"] = "FAC-1", ["entite"] = "XXX", ["client"] = "pas-un-guid",
        });
        var f = SyntheseEndpoints.Lire(q);
        Assert.Equal(new DateOnly(2026, 1, 1), f.Du);
        Assert.Equal(new DateOnly(2026, 12, 31), f.LivAu);
        Assert.Equal(1000.50m, f.Solde);
        Assert.Equal(20m, f.Tva);
        Assert.False(f.Confirme);
        Assert.Equal(("effet", "retourne", "sous-sol", "FAC-1"), (f.Mode, f.EtatReglement, f.Produit, f.Facture));
        Assert.True(f.Detail && f.TriLivraison && f.Groupage && f.GroupeProduit && f.AvecSurface);
        Assert.Null(f.Entite);
        Assert.Null(f.Client);
        Assert.Null(SyntheseEndpoints.Lire(new QueryCollection(new Dictionary<string, StringValues> { ["mode"] = "bitcoin", ["etatRgl"] = "x" })).Mode);
    }

    // ------------------------------------------------------------------ Groupages

    [Fact]
    public void Les_sous_totaux_par_client_et_la_liste_groupee_par_produit()
    {
        var s = new SectionEtat(null,
            [new ColonneEtat("client", "Client"), new ColonneEtat("produit", "Produits"), new ColonneEtat("mesure", "Mesure"),
             new ColonneEtat("quantite", "Quantité", TypesColonne.Surface, 1, true), new ColonneEtat("ht", "Montant HT", TypesColonne.Montant, 1, true),
             new ColonneEtat("prix", "Prix", TypesColonne.Montant)],
            [
                new LigneEtat(new Dictionary<string, object?> { ["client"] = "Zeta", ["produit"] = "RDC", ["mesure"] = "m²", ["quantite"] = 10m, ["ht"] = 100m, ["prix"] = 10m }),
                new LigneEtat(new Dictionary<string, object?> { ["client"] = "Alpha", ["produit"] = "R+1", ["mesure"] = "m²", ["quantite"] = 20m, ["ht"] = 300m, ["prix"] = 15m }),
                new LigneEtat(new Dictionary<string, object?> { ["client"] = "Zeta", ["produit"] = "R+1", ["mesure"] = "m²", ["quantite"] = 5m, ["ht"] = 50m, ["prix"] = 10m }),
                new LigneEtat(new Dictionary<string, object?> { ["client"] = "Alpha", ["produit"] = "RDC", ["mesure"] = "m²", ["quantite"] = 1m, ["ht"] = 10m, ["prix"] = 10m }),
            ]);
        var st = Groupage.SousTotaux(s, "client");
        Assert.Equal(6, st.Lignes.Count);
        Assert.Equal(["Alpha", "Alpha", "Total Alpha (2)", "Zeta", "Zeta", "Total Zeta (2)"], st.Lignes.Select(l => (string)l.Valeurs["client"]!));
        Assert.Equal(310m, st.Lignes[2].Valeurs["ht"]);
        Assert.Equal(GenresLigne.SousTotal, st.Lignes[5].Genre);
        // Le total de la section ne compte pas les sous-totaux.
        Assert.Equal(460m, st.Totaux["ht"]);
        Assert.Equal(4, st.Nombre);

        var parProduit = Groupage.Regrouper(s, "produit");
        Assert.Equal(["produit", "lignes", "mesure", "quantite", "ht"], parProduit.Colonnes.Select(c => c.Cle));
        Assert.Equal(["R+1", "RDC"], parProduit.Lignes.Select(l => (string)l.Valeurs["produit"]!));
        Assert.Equal((25m, 350m, 2), ((decimal)parProduit.Lignes[0].Valeurs["quantite"]!, (decimal)parProduit.Lignes[0].Valeurs["ht"]!, (int)parProduit.Lignes[0].Valeurs["lignes"]!));

        // Groupage par client et liste par produit : une ligne par client et produit, sous-totaux par client.
        var deux = Constructeur.Grouper(s, new FiltresEtat { Groupage = true, GroupeProduit = true });
        Assert.Equal(6, deux.Lignes.Count);
        Assert.Equal(4, deux.Nombre);
        Assert.Equal(150m, deux.Lignes[5].Valeurs["ht"]);
        // Le tri d'une section à sous-totaux garde ses groupes.
        Assert.Same(st, Constructeur.Trier(st, "ht", true));
    }

    // ------------------------------------------------------------------ États de la liste

    [Fact]
    public async Task Factures_non_soldees_avec_montant_solde_et_rappel_des_criteres()
    {
        var e = await Etat("factures-non-soldees");
        // F2 (BBR) est un trop-perçu : réglée 2 400 pour 2 400 TTC moins 120 d'avoir actif, solde dû négatif (décidé 2026-12-20).
        Assert.Equal(2, Lignes(e).Count);
        Assert.Equal(-120m, V(Assert.Single(Lignes(e), l => V(l, "numero") == "FAC-00001-2026-B"), "solde"));
        var f = Assert.Single(Lignes(e), l => V(l, "numero") == "FAC-00001-2026");
        Assert.Equal(("Alpha BTP", "FAC-00001-2026", "ADMIN"), (V(f, "client"), V(f, "numero"), V(f, "commercial")));
        Assert.Equal((18000m, 10000m, 3000m, 8000m, 20m), (V(f, "montant"), V(f, "regle"), V(f, "effets"), V(f, "solde"), V(f, "tva")));
        Assert.Equal("ht", CatalogueEtats.Trouver("produits-livres")!.Statistique);
        Assert.Equal("solde", e.Statistique);
        Assert.Empty(Lignes(await Etat("factures-non-soldees", new FiltresEtat { Solde = 8000.01m })));
        Assert.Single(Lignes(await Etat("factures-non-soldees", new FiltresEtat { Solde = 8000 })));
        Assert.Equal(-120m, V(Assert.Single(Lignes(await Etat("factures-non-soldees", new FiltresEtat(Commercial: ComB)))), "solde"));
        Assert.Empty(Lignes(await Etat("factures-non-soldees", new FiltresEtat(Du: J.AddDays(-20)))));
        Assert.Empty(Lignes(await Etat("factures-non-soldees", new FiltresEtat { Tva = 0 })));
        // Rappel des critères comme sous le titre des états imprimés de l'ancien logiciel, même vides.
        Assert.Contains("Client : ", e.Filtres);
        Assert.Contains("Commercial(e) : ", e.Filtres);
        Assert.Contains(e.Filtres, x => x.StartsWith("Date du : ") && x.Contains("Au : "));
        Assert.Contains("Montant solde >= : ", e.Filtres);
        Assert.DoesNotContain(e.Filtres, x => x.StartsWith("Nom du produit"));
        var avec = await Etat("factures-non-soldees", new FiltresEtat(Client: ClientA) { Solde = 100, Groupage = true });
        Assert.Contains("Client : Alpha BTP", avec.Filtres);
        Assert.Contains("Montant solde >= : 100,00", avec.Filtres);
        Assert.Contains("Groupage par client", avec.Filtres);
        Assert.Equal("Total Alpha BTP (1)", avec.Sections[0].Lignes[^1].Valeurs["client"]);
    }

    [Fact]
    public async Task Produits_livres_par_dalle_avec_produit_livraison_et_groupages()
    {
        var e = await Etat("produits-livres");
        var l = Lignes(e);
        Assert.Equal(["D1", "D2", "E1"], l.Select(x => V(x, "article")));
        Assert.Equal(["Plancher haut RDC", "Plancher haut sous-sol", "Plancher haut RDC"], l.Select(x => V(x, "produit")));
        Assert.All(l, x => Assert.Equal("m²", V(x, "mesure")));
        Assert.Equal(("Alpha BTP", "ADMIN", "BL-00001-2026", "Résidence Nouaceur"), (V(l[0], "client"), V(l[0], "commercial"), V(l[0], "numero"), V(l[0], "projet")));
        Assert.Equal((350m, 25000m), (e.Sections[0].Totaux["quantite"], e.Sections[0].Totaux["ht"]));

        Assert.Equal("D2", V(Assert.Single(Lignes(await Etat("produits-livres", new FiltresEtat { Produit = "Sous-Sol" }))), "article"));
        Assert.Equal("E1", V(Assert.Single(Lignes(await Etat("produits-livres", new FiltresEtat { LivDu = J.AddDays(-10) }))), "article"));
        // La période (Date du) n'est pas un critère de cet état : elle est ignorée.
        Assert.Equal(3, Lignes(await Etat("produits-livres", new FiltresEtat(Du: J))).Count);

        var parProduit = await Etat("produits-livres", new FiltresEtat { GroupeProduit = true });
        Assert.Equal(["Plancher haut RDC", "Plancher haut sous-sol"], Lignes(parProduit).Select(x => V(x, "produit")));
        Assert.Equal(300m, V(Lignes(parProduit)[0], "quantite"));
        var parClient = await Etat("produits-livres", new FiltresEtat { Groupage = true });
        Assert.Equal(5, parClient.Sections[0].Lignes.Count);
        Assert.Equal(15000m, parClient.Sections[0].Lignes[2].Valeurs["ht"]);
        Assert.Equal(25000m, parClient.Sections[0].Totaux["ht"]);
    }

    [Fact]
    public async Task Listes_des_BL_non_factures_et_factures_non_regles()
    {
        var nonFactures = Lignes(await Etat("bl-non-factures"));
        Assert.Equal("BL-00002-2026", V(Assert.Single(nonFactures), "numero"));
        Assert.Equal(5, V(nonFactures[0], "age"));

        var factures = Lignes(await Etat("bl-factures-non-regles"));
        var b = Assert.Single(factures);
        Assert.Equal(("BL-00001-2026", "FAC-00001-2026", 8000m), (V(b, "numero"), V(b, "facture"), V(b, "soldeFacture")));
        Assert.Empty(Lignes(await Etat("bl-factures-non-regles", new FiltresEtat { Solde = 9000 })));

        var tous = await Etat("liste-bl");
        Assert.Equal(2, Lignes(tous).Count);
        Assert.Equal("FAC-00001-2026", V(Lignes(tous)[0], "facture"));
        Assert.Equal("BL-00001-2026", V(Assert.Single(Lignes(await Etat("liste-bl", new FiltresEtat { Facture = "fac-00001-2026" }))), "numero"));
        var detail = await Etat("liste-bl", new FiltresEtat { Detail = true });
        Assert.Equal(3, Lignes(detail).Count);
        Assert.Contains(detail.Sections[0].Colonnes, c => c.Cle == "facture");
        // Tri sur date de livraison : le bon le plus ancien d'abord.
        Assert.Equal("BL-00001-2026", V(Lignes(await Etat("liste-bl", new FiltresEtat { TriLivraison = true }))[0], "numero"));
    }

    [Fact]
    public async Task Releve_clients_debit_credit_et_solde_progressif()
    {
        var e = await Etat("releve-clients");
        var lignes = e.Sections[0].Lignes;
        // Alpha : facture 18 000 au débit, virement 10 000 au crédit ; l'effet non échu et le chèque retourné n'y figurent pas.
        var alpha = lignes.TakeWhile(l => l.Ordinaire).ToList();
        Assert.Equal(["FAC-00001-2026", "REC-1"], alpha.Select(l => V(l, "piece")));
        Assert.Equal(8000m, V(alpha[^1], "solde"));
        var totalAlpha = lignes[alpha.Count];
        Assert.Equal(GenresLigne.SousTotal, totalAlpha.Genre);
        Assert.Equal((18000m, 10000m, 8000m), (V(totalAlpha, "debit"), V(totalAlpha, "credit"), V(totalAlpha, "solde")));
        // Beta : facture 2 400, avoir 120, chèque 2 400, remboursement 100 : solde -20 (créditeur).
        Assert.Equal(-20m, V(lignes[^1], "solde"));
        Assert.Equal(2, lignes.Count(l => !l.Ordinaire));

        var depuis = await Etat("releve-clients", new FiltresEtat(Du: J.AddDays(-10)));
        var premiere = depuis.Sections[0].Lignes[0];
        Assert.Equal(("Solde antérieur", 8000m), (V(premiere, "libelle"), V(premiere, "debit")));
        var gros = await Etat("releve-clients", new FiltresEtat { Solde = 1000 });
        Assert.Equal("Total Alpha BTP", Assert.Single(gros.Sections[0].Lignes, l => !l.Ordinaire).Valeurs["client"]);
    }

    [Fact]
    public async Task Reglements_par_mode_et_etat_et_detail_des_factures_reglees()
    {
        Assert.Equal(4, Lignes(await Etat("liste-reglements")).Count);
        Assert.Equal("Retourné impayé", V(Assert.Single(Lignes(await Etat("liste-reglements", new FiltresEtat { EtatReglement = "retourne" }))), "etat"));
        Assert.Equal(3000m, V(Assert.Single(Lignes(await Etat("liste-reglements", new FiltresEtat { EtatReglement = "non_echu" }))), "montant"));
        Assert.Equal(2400m, V(Assert.Single(Lignes(await Etat("liste-reglements", new FiltresEtat { Mode = "cheque" }))), "montant"));
        var reglements = await Etat("liste-reglements");
        Assert.Equal(15300m, reglements.Sections[0].Totaux["montant"]);

        var detail = Lignes(await Etat("detail-reglements-factures"));
        Assert.Equal("FAC-00001-2026", V(detail.Single(l => V(l, "recu") as string == "REC-1"), "factures"));
        Assert.Equal("Aucune facture", V(detail.Single(l => V(l, "recu") as string == "REC-3"), "factures"));
        Assert.Equal(["REC-1", "REC-2"], Lignes(await Etat("detail-reglements-factures", new FiltresEtat { Facture = "00001-2026" }))
            .Where(l => V(l, "factures") as string != "Aucune facture").Select(l => V(l, "recu")).ToList());
    }

    [Fact]
    public async Task Commandes_non_soldees_devis_avoirs_produits_factures_et_projets()
    {
        var commandes = Lignes(await Etat("commandes-non-soldees"));
        Assert.Equal(2, commandes.Count);
        var p1 = commandes.Single(l => V(l, "code") as string == "APT-2026-00001");
        Assert.Equal((23000m, 15000m, 8000m, 8000m), (V(p1, "commande"), V(p1, "livre"), V(p1, "resteLivrer"), V(p1, "resteFacturer")));
        var detail = Assert.Single(Lignes(await Etat("commandes-non-soldees", new FiltresEtat { Detail = true })));
        Assert.Equal(("D3", 80m, 8000m), (V(detail, "article"), V(detail, "quantite"), V(detail, "ht")));
        Assert.True(CalculsListes.CommandeNonSoldee(100, 100, 50));
        Assert.False(CalculsListes.CommandeNonSoldee(100, 120, 100));

        Assert.Equal(3, Lignes(await Etat("liste-devis")).Count);
        Assert.Equal(2, Lignes(await Etat("liste-devis", new FiltresEtat { Confirme = true })).Count);
        Assert.Equal("DEV-2", V(Assert.Single(Lignes(await Etat("liste-devis", new FiltresEtat { Confirme = false }))), "numero"));
        var surface = await Etat("liste-devis", new FiltresEtat { AvecSurface = true });
        Assert.Equal(470m, surface.Sections[0].Totaux["surface"]);
        Assert.DoesNotContain((await Etat("liste-devis")).Sections[0].Colonnes, c => c.Cle == "surface");

        var avoir = Assert.Single(Lignes(await Etat("liste-avoirs")));
        Assert.Equal(("AV-00001-2026", "FAC-00001-2026-B", "Partiel", 120m), (V(avoir, "numero"), V(avoir, "facture"), V(avoir, "type"), V(avoir, "ttc")));

        var produits = Lignes(await Etat("produits-factures"));
        Assert.Equal(3, produits.Count);
        Assert.Equal(17000m, produits.Sum(l => Calculs.EnDecimal(V(l, "ht"))));
        Assert.Equal("D1", V(Assert.Single(Lignes(await Etat("produits-factures", new FiltresEtat { Produit = "rdc" }))), "article"));
        Assert.Equal(2, Lignes(await Etat("produits-factures", new FiltresEtat { Facture = "FAC-00001-2026" })).Count(l => V(l, "numero") as string == "FAC-00001-2026"));
        Assert.Equal(2, Lignes(await Etat("liste-factures")).Count);
        Assert.Equal(3, Lignes(await Etat("liste-factures", new FiltresEtat { Detail = true })).Count);

        Assert.Equal(2, Lignes(await Etat("liste-projets")).Count);
        Assert.Empty(Lignes(await Etat("liste-projets", new FiltresEtat { Confirme = false })));
        Assert.Equal("BBR-2026-00001", V(Assert.Single(Lignes(await Etat("liste-projets", new FiltresEtat(Choix: "etude")))), "code"));
        var fr = Lignes(await Etat("factures-reglements"));
        Assert.Equal(2, fr.Count);
        Assert.Equal("APT-2026-00001", V(Assert.Single(Lignes(await Etat("factures-reglements", new FiltresEtat { Solde = 1 }))), "code"));
    }

    [Fact]
    public void Etat_et_retenue_d_un_reglement()
    {
        var r = new ReglementSynthese(Guid.NewGuid(), Entites.Apt, P1, "", ClientA, "", J, "effet", 10, null, null, J.AddDays(3), null, false, false, false, null, null);
        Assert.Equal("non_echu", CalculsListes.EtatReglement(r, J));
        Assert.Equal("encaisse", CalculsListes.EtatReglement(r, J.AddDays(3)));
        Assert.Equal("retourne", CalculsListes.EtatReglement(r with { Annule = true, RetourneImpaye = true }, J));
        Assert.Equal("annule", CalculsListes.EtatReglement(r with { Annule = true }, J));
        Assert.Equal("remboursement", CalculsListes.EtatReglement(r with { Remboursement = true, Mode = "virement" }, J));
        Assert.False(CalculsListes.EtatRetenu(r with { Annule = true }, J, null));
        Assert.True(CalculsListes.EtatRetenu(r with { Annule = true }, J, "annule"));
        Assert.True(CalculsListes.Contient("ETE", "Été"));
        Assert.True(CalculsListes.Contient(null, "x"));
    }

    /// <summary>
    /// Chaque état de la liste se calcule sur le jeu simulé, s'imprime et s'exporte, avec et sans ses cases (détail, groupages). Avec la variable
    /// PROGIX_APERCUS_PDF, les PDF sont déposés dans ce dossier pour être relus (factures non soldées et produits livrés sur un jeu plus fourni).
    /// </summary>
    [Fact]
    public async Task Chaque_etat_de_la_liste_se_calcule_s_imprime_et_s_exporte()
    {
        var dossier = Environment.GetEnvironmentVariable("PROGIX_APERCUS_PDF");
        foreach (var def in CatalogueEtats.Tous.Where(e => e.Requis is null))
            foreach (var f in new[] { new FiltresEtat(), new FiltresEtat { Detail = true, Groupage = true, GroupeProduit = true, AvecSurface = true } })
            {
                var e = await Etat(def.Code, f);
                var pdf = EtatsPdf.Generer(Exports.VersPdf(e, "Test"));
                Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
                Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(Exports.Excel(e), 0, 2));
            }
        if (string.IsNullOrEmpty(dossier)) return;
        var gros = JeuFourni();
        foreach (var (code, f, nom) in new[]
        {
            ("factures-non-soldees", new FiltresEtat(), "liste-factures-non-soldees"), ("produits-livres", new FiltresEtat(), "liste-produits-livres"),
            ("produits-livres", new FiltresEtat { Groupage = true }, "liste-produits-livres-groupage"), ("releve-clients", new FiltresEtat(), "releve-clients"),
        })
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{nom}.pdf"), EtatsPdf.Generer(Exports.VersPdf(await Etat(code, f, gros), "Test")));
    }

    /// <summary>Jeu plus fourni pour les aperçus : une quarantaine de clients, de bons et de factures.</summary>
    private static Donnees JeuFourni()
    {
        var d = new Donnees();
        string[] noms = ["ABMA PROMOTION", "ABOUT BUILDING", "ADIL EL MERNISSI", "AGB ECO CONSTRUCTION", "AL IKHAE", "ALLA INVEST", "AM BUILDMAR", "BATI GLORIOUS CONSTRUCTION",
            "CAPLOGE", "CMM", "GLORIOUS TRAVAUX", "H-TECH", "JORCA", "LMA CONSTRUCTION", "MAISON MODERNE DE CONSTRUCTION", "MERJAA BUILDING", "SIBAMER"];
        string[] villes = ["NOUACEUR-PARKING", "DAR BOUAZZA", "CASABLANCA", "SKHIRAT", "AGADIR", "CALIFORNIE-CASA", "BOUSKOURA", "SIDI RAHAL", "TANGER-IMM SOMA"];
        string[] emplacements = ["Plancher haut sous-sol", "Plancher haut RDC", "Plancher haut R+1", "Plancher haut RDJ", "Mezzanine"];
        for (var i = 0; i < 40; i++)
        {
            var client = Guid.NewGuid(); var projet = Guid.NewGuid(); var dalle = Guid.NewGuid();
            var entite = i % 3 == 0 ? Entites.Bbr : Entites.Apt;
            d.Noms[client] = noms[i % noms.Length] + (i >= noms.Length ? $" {i / noms.Length + 1}" : "");
            var surface = 50 + i * 37 % 1500;
            var prix = 85 + i % 7 * 15;
            d.Projets.Add(new ProjetSynthese(projet, $"APT-2026-{i + 1:00000}", villes[i % villes.Length], entite, client, "realisation", "En réalisation", null, null,
                null, i % 4 == 0 ? "BECOMAR" : "ADMIN", J.AddDays(-200 + i), false,
                [new DalleSynthese(dalle, $"SSOUL{i % 5}", emplacements[i % emplacements.Length], surface, 11, 11, null)]));
            var factureId = Guid.NewGuid();
            var ht = surface * prix;
            d.Bons.Add(new BonSynthese(Guid.NewGuid(), $"BL-{i + 1:00000}-2026", entite, projet, client, J.AddDays(-180 + i * 4), surface, factureId, [dalle], ht, ht * 1.2m,
                [new LigneBonSynthese(dalle, $"SSOUL{i % 5}", emplacements[i % emplacements.Length], surface, prix, ht)]));
            var ttc = ht * 1.2m;
            var regle = i % 5 == 0 ? 0 : Math.Round(ttc * (i % 4) / 4m, 2);
            if (i % 13 == 6) regle = Math.Round(ttc * 1.1m, 2); // trop-perçu : solde dû négatif
            d.Factures.Add(new FactureSynthese(factureId, $"FAC-{i + 1:00000}-2026", entite, projet, "", client, d.Noms[client], J.AddDays(-170 + i * 4), J.AddDays(-140 + i * 4),
                ht, ttc, regle, 0, [], i % 9 == 0 ? 0 : 20, [new LigneFactureSynthese(dalle, "", surface, prix, ht)]));
            if (regle > 0)
                d.Reglements.Add(new ReglementSynthese(Guid.NewGuid(), entite, projet, "", client, "", J.AddDays(-160 + i * 4), "virement", regle, $"VIR-{i}", null, null,
                    $"REC-{i + 1:00000}-2026", false, false, false, null, null, null, [dalle]));
        }
        return d;
    }
}
