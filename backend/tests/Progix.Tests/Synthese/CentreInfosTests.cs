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
    private static readonly DateOnly J = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly Guid ClientA = Guid.NewGuid(), ClientB = Guid.NewGuid(), ComA = Guid.NewGuid(), ComB = Guid.NewGuid();
    private static readonly Guid P1 = Guid.NewGuid(), P2 = Guid.NewGuid();
    private static readonly Guid D1 = Guid.NewGuid(), D2 = Guid.NewGuid(), D3 = Guid.NewGuid(), E1 = Guid.NewGuid();
    private static readonly Guid F1 = Guid.NewGuid(), F2 = Guid.NewGuid();

    // ------------------------------------------------------------------ Contrats simulés

    private sealed class Donnees : ISyntheseProjets, ISituationsProjets, ISynthesePieces, ISyntheseDevis, ISyntheseNegoce, IPartenairesLookup, IProjetsLookup, IDevisLookup,
        ICarnetProjets
    {
        public List<ProjetSynthese> Projets { get; } = [];
        public List<FactureSynthese> Factures { get; } = [];
        public List<ReglementSynthese> Reglements { get; } = [];
        public List<BonSynthese> Bons { get; } = [];
        public List<DevisSynthese> Devis { get; } = [];
        public List<StockSynthese> Stock { get; } = [];
        public List<AchatSynthese> Achats { get; } = [];
        public List<MouvementSynthese> Mouvements { get; } = [];
        public Dictionary<Guid, CommandeProjet> Commandes { get; } = [];
        public Dictionary<Guid, List<DevisValide>> Valides { get; } = [];
        public Dictionary<Guid, SituationProjet> Situations { get; } = [];
        public Dictionary<Guid, string> Noms { get; } = [];

        // Une seule source de pièces simulée : la post-tension (les pièces de vente directe portent leur propre source).
        public string Source => SourcesPieces.Projets;

        public Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProjetSynthese>>(Projets.Where(p => entite is null || p.Entite == entite).ToList());
        public Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SituationProjet>>(projetIds.Where(Situations.ContainsKey).Select(i => Situations[i]).ToList());
        public Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DepenseSynthese>>([]);
        public Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<FactureSynthese>>(Factures.Where(f => entite is null || f.Entite == entite).ToList());
        public Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReglementSynthese>>(Reglements.Where(r => r.Date >= du && r.Date <= au && (entite is null || r.Entite == entite)).ToList());
        public Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<BonSynthese>>(Bons.Where(b => entite is null || b.Entite == entite).ToList());
        public Task<IReadOnlyList<DevisSynthese>> DevisAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DevisSynthese>>(Devis.Where(d => entite is null || d.Entite == entite).ToList());
        public Task<IReadOnlyList<StockSynthese>> StockAsync(string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<StockSynthese>>(Stock.Where(s => entite is null || s.Entite == entite).ToList());
        public Task<IReadOnlyList<AchatSynthese>> AchatsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AchatSynthese>>(Achats.Where(a => a.Date >= du && a.Date <= au && (entite is null || a.Entite == entite)).ToList());
        public Task<IReadOnlyList<MouvementSynthese>> MouvementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MouvementSynthese>>(Mouvements.Where(m => m.Date >= du && m.Date <= au && (entite is null || m.Entite == entite)).ToList());
        public Task<IReadOnlyDictionary<Guid, CommandeProjet>> ValidesParProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, CommandeProjet>>(Commandes.Where(c => projetIds.Contains(c.Key)).ToDictionary());
        public Task<IReadOnlyList<DevisValide>> ValidesAsync(Guid projetId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DevisValide>>(Valides.GetValueOrDefault(projetId) ?? []);
        public Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(ids.Where(Noms.ContainsKey).Distinct().ToDictionary(i => i, i => Noms[i]));
        public Task<IReadOnlyList<ActiviteResume>> ActivitesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ActiviteResume>>([]);
        public Task<IReadOnlyList<LivraisonsProjet>> LivraisonsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LivraisonsProjet>>([]);

        Task<IReadOnlyList<Guid>> IPartenairesLookup.RechercherAsync(string texte, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, PartenaireFiche>> FichesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PartenaireFiche?> FicheGroupeAsync(string entite, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PartenaireLegal?> LegalAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, PartenaireIdentite>> IdentitesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default) => throw new NotSupportedException();
        Task<IReadOnlyDictionary<Guid, ProjetResume>> IProjetsLookup.ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        Task<IReadOnlyList<Guid>> IProjetsLookup.RechercherAsync(string texte, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ProjetsDeLIngenieurAsync(Guid userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ProjetsDuCommercialAsync(Guid userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<string?> DevisSurAutreSurfaceAsync(Guid dalleId, decimal surface, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static LigneBonSynthese LB(Guid dalle, string reference, string emplacement, decimal surface, decimal prix) =>
        new(dalle, reference, emplacement, surface, prix, surface * prix);

    private static ProjetSynthese Projet(Guid id, string code, string libelle, string entite, Guid client, string statut, string statutLibelle, string? ville,
        Guid? commercialId, string? commercial, DateOnly creation, IReadOnlyList<ZoneSynthese> zones, string activite = "post_tension", string activiteLibelle = "Post-tension") =>
        new(id, code, libelle, entite, client, statut, statutLibelle, activite, activiteLibelle, false, null, ville, commercialId, commercial, creation, false, zones);

    private static CommandeProjet Commande(Guid projet, decimal ht, decimal ttc, DateTime validation, params Guid[] zones) => new(projet, ht, ttc, validation, zones);

    private static DevisValide Valide(decimal ht, Dictionary<Guid, decimal> prix) => new(Guid.NewGuid(), "DEV", 1, DateTime.UtcNow, ht, prix);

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
        d.Projets.Add(Projet(P1, "APT-2026-00001", "Résidence Nouaceur", Entites.Apt, ClientA, "realisation", "En réalisation", "Nouaceur", ComA, "ADMIN", J.AddDays(-90),
            [new ZoneSynthese(D1, "D1", "Plancher haut RDC", 100, 5, 11, "Coulage"), new ZoneSynthese(D2, "D2", "Plancher haut sous-sol", 50, 11, 11, null),
             new ZoneSynthese(D3, "D3", "Plancher haut R+1", 80, 0, 11, "Plans")]));
        d.Projets.Add(Projet(P2, "BBR-2026-00001", "Villa Skhirat", Entites.Bbr, ClientB, "etude", "En étude", "Skhirat", ComB, "BECOMAR", J.AddDays(-40),
            [new ZoneSynthese(E1, "E1", "Plancher haut RDC", 200, 2, 11, "Coffrage")]));
        d.Commandes[P1] = Commande(P1, 23000, 27600, DateTime.UtcNow.AddDays(-80), D1, D2, D3);
        d.Commandes[P2] = Commande(P2, 10000, 12000, DateTime.UtcNow.AddDays(-30), E1);
        d.Valides[P1] = [Valide(23000, new() { [D1] = 100, [D2] = 100, [D3] = 100 })];
        d.Valides[P2] = [Valide(10000, new() { [E1] = 50 })];
        d.Bons.Add(new BonSynthese(SourcesPieces.Projets, Guid.NewGuid(), "BL-00001-2026", Entites.Apt, P1, ClientA, J.AddDays(-30), F1, false, 15000, 18000,
            [LB(D1, "D1", "Plancher haut RDC", 100, 100), LB(D2, "D2", "Plancher haut sous-sol", 50, 100)]));
        d.Bons.Add(new BonSynthese(SourcesPieces.Projets, Guid.NewGuid(), "BL-00002-2026", Entites.Bbr, P2, ClientB, J.AddDays(-5), null, true, 10000, 12000,
            [LB(E1, "E1", "Plancher haut RDC", 200, 50)]));
        d.Factures.Add(new FactureSynthese(SourcesPieces.Projets, F1, "FAC-00001-2026", Entites.Apt, P1, "APT-2026-00001", ClientA, "Alpha BTP", J.AddDays(-28), J.AddDays(2),
            15000, 18000, 10000, 3000, [], 20,
            [new LigneFactureSynthese(D1, "D1 · Plancher haut RDC", 100, 100, 10000), new LigneFactureSynthese(D2, "D2 · Plancher haut sous-sol", 50, 100, 5000)], false));
        d.Factures.Add(new FactureSynthese(SourcesPieces.Projets, F2, "FAC-00001-2026-B", Entites.Bbr, P2, "BBR-2026-00001", ClientB, "Beta Immo", J.AddDays(-25), J.AddDays(5),
            2000, 2400, 2400, 0, [new AvoirSynthese("AV-00001-2026", J.AddDays(-4), 100, 120, false, false), new AvoirSynthese("AV-00002-2026", J.AddDays(-3), 50, 60, false, true)],
            20, [new LigneFactureSynthese(null, "Acompte 20 %", null, null, 2000)], false));
        ReglementSynthese R(Guid projet, Guid client, string entite, int jours, string mode, decimal montant, Guid[] dalles, bool remboursement = false,
            bool annule = false, bool retourne = false, DateOnly? echeance = null, string? recu = null) =>
            new(SourcesPieces.Projets, Guid.NewGuid(), entite, projet, "", client, "", J.AddDays(jours), mode, montant, $"REF{montant}", "Banque", echeance, recu,
                remboursement, annule, retourne, retourne ? J.AddDays(jours + 2) : null, null, null, dalles);
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -20, "virement", 10000, [D1], recu: "REC-1"));
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -10, "effet", 3000, [D2], echeance: J.AddDays(30), recu: "REC-2"));
        d.Reglements.Add(R(P2, ClientB, Entites.Bbr, -3, "cheque", 2400, [E1], recu: "REC-3"));
        d.Reglements.Add(R(P1, ClientA, Entites.Apt, -15, "cheque", 500, [D3], annule: true, retourne: true));
        d.Reglements.Add(R(P2, ClientB, Entites.Bbr, -1, "virement", 100, [E1], remboursement: true));
        DevisSynthese Dv(string numero, int version, string entite, Guid projet, string etat, int jours, int? remis, int? valide, decimal ht, decimal ttc, string com,
            decimal surface) => new(SourcesPieces.Projets, Guid.NewGuid(), numero, version, null, entite, projet, null, etat, etat, etat == "valide", etat == "remplace",
            J.AddDays(jours), remis is { } r ? DateTime.UtcNow.AddDays(r) : null, valide is { } v ? DateTime.UtcNow.AddDays(v) : null, ht, ttc, com, surface);
        d.Devis.Add(Dv("DEV-1", 1, Entites.Apt, P1, "valide", -85, -84, -80, 23000, 27600, "ADMIN", 230));
        d.Devis.Add(Dv("DEV-2", 1, Entites.Apt, P1, "envoye", -10, -9, null, 5000, 6000, "ADMIN", 40));
        d.Devis.Add(Dv("DEV-3", 2, Entites.Bbr, P2, "valide", -35, -34, -30, 10000, 12000, "BECOMAR", 200));
        d.Devis.Add(Dv("DEV-3", 1, Entites.Bbr, P2, "remplace", -38, null, null, 9000, 10800, "BECOMAR", 200));
        d.Situations[P1] = new SituationProjet(P1, 27600, 18000, 0, 10000, 3000, 8000, 0);
        d.Situations[P2] = new SituationProjet(P2, 12000, 2400, 120, 2300, 0, 0, 0);
        return d;
    }

    /// <summary>
    /// Le jeu de base plus le négoce : une vente directe BECOMAR sans projet à Beta Immo (facture FV1 de 10 sacs de ciment à 50 DH, réglée 300, bon BLV1),
    /// une facture de cession à la société du groupe (écartée), le stock de deux articles, un achat partiellement reçu et trois mouvements de stock.
    /// </summary>
    private static Donnees JeuNegoce()
    {
        var d = Jeu();
        var fv = Guid.NewGuid();
        var groupe = Guid.NewGuid();
        d.Noms[groupe] = "AFRICA PT (groupe)";
        d.Factures.Add(new FactureSynthese(SourcesPieces.Negoce, fv, "FV-00001-2026", Entites.Bbr, null, null, ClientB, "Beta Immo", J.AddDays(-6), J.AddDays(24), 500, 600, 300,
            0, [], 20, [new LigneFactureSynthese(null, "Ciment CPJ 45", 10, 50, 500, "sac", "CIM45", "Liants")], false));
        d.Factures.Add(new FactureSynthese(SourcesPieces.Negoce, Guid.NewGuid(), "FV-00002-2026", Entites.Bbr, null, null, groupe, "AFRICA PT", J.AddDays(-6), J.AddDays(24),
            1000, 1200, 0, 0, [], 20, [new LigneFactureSynthese(null, "Toron T15,7", 1, 1000, 1000, "t", "TOR157", "Aciers")], false, Cession: true));
        d.Bons.Add(new BonSynthese(SourcesPieces.Negoce, Guid.NewGuid(), "BLV-00001-2026", Entites.Bbr, null, ClientB, J.AddDays(-7), null, false, 500, 600,
            [new LigneBonSynthese(null, "CIM45", "Ciment CPJ 45", 10, 50, 500, "sac", "Liants")]));
        d.Reglements.Add(new ReglementSynthese(SourcesPieces.Negoce, Guid.NewGuid(), Entites.Bbr, null, null, ClientB, "Beta Immo", J.AddDays(-2), "especes", 300, null, null, null,
            null, false, false, false, null, null, fv, []));
        d.Stock.Add(new StockSynthese(Entites.Bbr, "CIM45", "Ciment CPJ 45", "Liants", "sac", 40, 50, 45, 50));
        d.Stock.Add(new StockSynthese(Entites.Apt, "CIM45", "Ciment CPJ 45", "Liants", "sac", 0, 10, 45, 50));
        d.Stock.Add(new StockSynthese(Entites.Apt, "TOR157", "Toron T15,7", "Aciers", "t", 3.5m, 1, 9000, 11000));
        d.Achats.Add(new AchatSynthese(Guid.NewGuid(), "CA-00001-2026", Entites.Bbr, "Ciments du Maroc", J.AddDays(-20), "partielle", 6000, 0, false,
            [new LigneAchatSynthese("CIM45", "Ciment CPJ 45", "Liants", "sac", 100, 60, 50)]));
        d.Achats.Add(new AchatSynthese(Guid.NewGuid(), "CA-00002-2026", Entites.Apt, "Sonasid", J.AddDays(-15), "recue", 12000, 12000, false,
            [new LigneAchatSynthese("TOR157", "Toron T15,7", "Aciers", "t", 1, 1, 10000)]));
        d.Mouvements.Add(new MouvementSynthese(Guid.NewGuid(), Entites.Bbr, J.AddDays(-18), "entree", "CIM45", "Ciment CPJ 45", "Liants", "sac", 60, 50, "Réception CA-00001-2026",
            "reception", "CA-00001-2026", "ADMIN"));
        d.Mouvements.Add(new MouvementSynthese(Guid.NewGuid(), Entites.Bbr, J.AddDays(-7), "sortie", "CIM45", "Ciment CPJ 45", "Liants", "sac", -10, 45, "Livraison", "bl", "BLV-00001-2026",
            "ADMIN"));
        d.Mouvements.Add(new MouvementSynthese(Guid.NewGuid(), Entites.Bbr, J.AddDays(-4), "sortie", "CIM45", "Ciment CPJ 45", "Liants", "sac", -10, 45, "Casse au dépôt", null, null,
            "ADMIN"));
        return d;
    }

    private static Task<EtatSynthese> Etat(string code, FiltresEtat? f = null, Donnees? d = null)
    {
        d ??= Jeu();
        var c = new Constructeur(new Sources(d, d, d, d, d, d, [], [], [], [], [d], [], [d], [d]));
        return c.ConstruireAsync(CatalogueEtats.Trouver(code)!, f ?? new FiltresEtat(), CancellationToken.None);
    }

    private static List<LigneEtat> Lignes(EtatSynthese e, int section = 0) => e.Sections[section].Lignes.Where(l => l.Ordinaire).ToList();
    private static object? V(LigneEtat l, string cle) => l.Valeurs.GetValueOrDefault(cle);

    // ------------------------------------------------------------------ Catalogue et critères

    [Fact]
    public void Le_catalogue_suit_l_ancien_logiciel_et_chaque_etat_declare_ses_criteres()
    {
        var liste = CatalogueEtats.Tous.Where(e => e.Theme == CatalogueEtats.PartieListe).Select(e => e.Titre).ToList();
        // L'ordre et les noms de l'ancien logiciel, états du stock compris (le négoce les alimente).
        Assert.Equal(
        [
            "Liste des projets", "Liste des factures", "État des factures / règlements", "Liste des factures non soldées", "Liste des règlements",
            "Liste des produits", "Liste des produits en rupture de stock", "Liste des produits commandés", "Liste des produits commandés non soldés",
            "Liste des produits livrés", "Liste des BL", "Liste des BL non facturés", "Liste des BL facturés non réglés", "Liste des entrées stock",
            "Liste des sorties hors-ventes", "Liste des devis", "Détail règlements / factures", "Liste des avoirs", "Liste des commandés non soldés",
            "Liste des produits facturés", "Liste des produits en stock", "Relevé clients",
        ], liste);
        Assert.Equal(36, CatalogueEtats.Tous.Count);
        // Les autres états de la refonte sont gardés : fiches, situation des clients, balance âgée, impayés avec relances, commercial, exécution, négoce.
        Assert.Equal(
        [
            "fiche-client", "fiche-projet", "clients", "impayes", "balance-agee", "depenses-tresorerie", "chiffre-affaires", "devis", "demandes-devis",
            "reclamations", "non-livres", "avancement", "ventes-directes", "achats",
        ], CatalogueEtats.Tous.Where(e => e.Theme == CatalogueEtats.PartieAutres).Select(e => e.Code));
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
        Assert.Equal("produits-stock", CatalogueEtats.Trouver("stock")!.Code);
        // Famille et mesure ont maintenant des données (négoce) ; le camion, les dates de remise et de valeur, le montant non affecté n'en ont pas.
        Assert.Equal([Criteres.DetailBl, Criteres.DateRemise, Criteres.DateValeur, Criteres.Camion, Criteres.NonAffecte], Criteres.SansDonnee);
        Assert.True(new[] { Criteres.Famille, Criteres.Produit, Criteres.Mesure }.All(CatalogueEtats.Trouver("produits-factures")!.Prend));
        Assert.True(CatalogueEtats.Trouver("liste-factures")!.Prend(Criteres.Activite));
        Assert.Null(CatalogueEtats.Trouver("inconnu"));
    }

    [Fact]
    public void Seuls_les_criteres_de_l_etat_sont_pris_en_compte()
    {
        var f = new FiltresEtat(J.AddDays(-5), J, Entites.Apt, ClientA, P1, null, ComA, "echues")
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
        var r = new ReglementSynthese(SourcesPieces.Projets, Guid.NewGuid(), Entites.Apt, P1, "", ClientA, "", J, "effet", 10, null, null, J.AddDays(3), null, false, false,
            false, null, null, null, []);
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
                var e = await Etat(def.Code, f, JeuNegoce());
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
            ("liste-produits", new FiltresEtat(), "liste-produits"), ("produits-stock", new FiltresEtat(), "liste-produits-en-stock"),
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
            d.Projets.Add(Projet(projet, $"APT-2026-{i + 1:00000}", villes[i % villes.Length], entite, client, "realisation", "En réalisation", null,
                null, i % 4 == 0 ? "BECOMAR" : "ADMIN", J.AddDays(-200 + i),
                [new ZoneSynthese(dalle, $"SSOUL{i % 5}", emplacements[i % emplacements.Length], surface, 11, 11, null)]));
            var factureId = Guid.NewGuid();
            var ht = surface * prix;
            d.Bons.Add(new BonSynthese(SourcesPieces.Projets, Guid.NewGuid(), $"BL-{i + 1:00000}-2026", entite, projet, client, J.AddDays(-180 + i * 4), factureId, false, ht,
                ht * 1.2m, [new LigneBonSynthese(dalle, $"SSOUL{i % 5}", emplacements[i % emplacements.Length], surface, prix, ht)]));
            var ttc = ht * 1.2m;
            var regle = i % 5 == 0 ? 0 : Math.Round(ttc * (i % 4) / 4m, 2);
            if (i % 13 == 6) regle = Math.Round(ttc * 1.1m, 2); // trop-perçu : solde dû négatif
            d.Factures.Add(new FactureSynthese(SourcesPieces.Projets, factureId, $"FAC-{i + 1:00000}-2026", entite, projet, "", client, d.Noms[client], J.AddDays(-170 + i * 4),
                J.AddDays(-140 + i * 4), ht, ttc, regle, 0, [], i % 9 == 0 ? 0 : 20, [new LigneFactureSynthese(dalle, "", surface, prix, ht)], false));
            if (regle > 0)
                d.Reglements.Add(new ReglementSynthese(SourcesPieces.Projets, Guid.NewGuid(), entite, projet, "", client, "", J.AddDays(-160 + i * 4), "virement", regle,
                    $"VIR-{i}", null, null, $"REC-{i + 1:00000}-2026", false, false, false, null, null, null, [dalle]));
        }
        string[] familles = ["Aciers", "Liants", "Gaines", "Ancrages"];
        for (var i = 0; i < 24; i++)
            d.Stock.Add(new StockSynthese(i % 2 == 0 ? Entites.Apt : Entites.Bbr, $"ART-{i + 1:000}", $"Article de négoce numéro {i + 1}", familles[i % 4],
                i % 3 == 0 ? "t" : i % 3 == 1 ? "u" : "ml", i % 5 == 0 ? 0 : 12.5m * i, 10, 35 + i * 3, 50 + i * 4));
        return d;
    }

    // ------------------------------------------------------------------ Refonte : activité, négoce, cessions, compte limité

    [Fact]
    public async Task Les_ventes_directes_entrent_dans_les_listes_et_le_critere_activite_les_isole()
    {
        var d = JeuNegoce();
        var factures = Lignes(await Etat("liste-factures", null, d));
        // La facture de vente directe y est, sans projet (« Vente directe ») ; la cession à une société du groupe en est écartée (D18).
        Assert.Equal(3, factures.Count);
        Assert.Equal("Vente directe", V(factures.Single(l => V(l, "numero") as string == "FV-00001-2026"), "projet"));
        Assert.DoesNotContain(factures, l => V(l, "numero") as string == "FV-00002-2026");
        Assert.Equal("FV-00001-2026", V(Assert.Single(Lignes(await Etat("liste-factures", new FiltresEtat(Activite: CatalogueEtats.VenteDirecte), d))), "numero"));
        Assert.Equal(2, Lignes(await Etat("liste-factures", new FiltresEtat(Activite: "post_tension"), d)).Count);
        // Une vente directe n'a pas de commercial : elle disparaît quand on filtre par commercial.
        Assert.DoesNotContain(Lignes(await Etat("liste-factures", new FiltresEtat(Commercial: ComB), d)), l => V(l, "numero") as string == "FV-00001-2026");

        // Produits facturés : l'article avec sa mesure ; famille et mesure filtrent (une dalle n'a pas de famille).
        var ciment = Assert.Single(Lignes(await Etat("produits-factures", new FiltresEtat { Famille = "liants" }, d)));
        Assert.Equal(("CIM45", "Ciment CPJ 45", "sac", 10m, 500m), (V(ciment, "article"), V(ciment, "produit"), V(ciment, "mesure"), V(ciment, "quantite"), V(ciment, "ht")));
        Assert.Equal(2, Lignes(await Etat("produits-factures", new FiltresEtat { Mesure = "m²" }, d)).Count);
        Assert.Equal("CIM45", V(Assert.Single(Lignes(await Etat("produits-livres", new FiltresEtat { Mesure = "SAC" }, d))), "article"));

        // Règlements et relevé : le paiement de la vente directe, rattaché à sa facture.
        var detail = Lignes(await Etat("detail-reglements-factures", new FiltresEtat { Mode = "especes" }, d));
        Assert.Equal("FV-00001-2026", V(Assert.Single(detail), "factures"));
        var soldees = Lignes(await Etat("factures-non-soldees", new FiltresEtat(Activite: CatalogueEtats.VenteDirecte), d));
        Assert.Equal(300m, V(Assert.Single(soldees), "solde"));
        // Le bon de vente directe, entièrement facturé, n'est pas dans les BL non facturés.
        Assert.DoesNotContain(Lignes(await Etat("bl-non-factures", null, d)), l => V(l, "numero") as string == "BLV-00001-2026");
    }

    [Fact]
    public async Task Les_etats_du_stock_de_l_ancien_logiciel_se_calculent_sur_le_negoce()
    {
        var d = JeuNegoce();
        Assert.Equal(3, Lignes(await Etat("liste-produits", null, d)).Count);
        Assert.Equal("TOR157", V(Assert.Single(Lignes(await Etat("liste-produits", new FiltresEtat { Famille = "Aciers" }, d))), "article"));
        // Rupture : stock nul chez AFRICA PT ; sous le seuil : le ciment de BECOMAR (40 pour un seuil de 50) et celui d'AFRICA PT.
        var rupture = Assert.Single(Lignes(await Etat("produits-rupture", null, d)));
        Assert.Equal((Entites.Apt, 0m), (V(rupture, "entite"), V(rupture, "quantite")));
        Assert.Equal(2, Lignes(await Etat("produits-rupture", new FiltresEtat(Choix: "sous_seuil"), d)).Count);
        var enStock = await Etat("produits-stock", null, d);
        Assert.Equal(2, Lignes(enStock).Count);
        Assert.Equal(40 * 45m + 3.5m * 9000, enStock.Sections[0].Totaux["valeur"]);
        Assert.Equal("CIM45", V(Assert.Single(Lignes(await Etat("produits-stock", new FiltresEtat(Entite: Entites.Bbr), d))), "article"));

        var commandes = Lignes(await Etat("produits-commandes", null, d));
        Assert.Equal(2, commandes.Count);
        var nonSoldes = Assert.Single(Lignes(await Etat("produits-commandes-non-soldes", null, d)));
        Assert.Equal((100m, 60m, 40m, 2000m), (V(nonSoldes, "quantite"), V(nonSoldes, "recue"), V(nonSoldes, "reste"), V(nonSoldes, "resteHt")));

        var entrees = Assert.Single(Lignes(await Etat("entrees-stock", null, d)));
        Assert.Equal((60m, 3000m, "Réception CA-00001-2026"), (V(entrees, "quantite"), V(entrees, "valeur"), V(entrees, "origine")));
        // Sorties hors-ventes : la casse au dépôt, pas la livraison du bon de vente.
        var sortie = Assert.Single(Lignes(await Etat("sorties-hors-ventes", null, d)));
        Assert.Equal((10m, "Casse au dépôt"), (V(sortie, "quantite"), V(sortie, "origine")));
        Assert.True(CalculsListes.SortieHorsVente(d.Mouvements[2]));
        Assert.False(CalculsListes.SortieHorsVente(d.Mouvements[1]));
        Assert.True(CalculsListes.EntreeStock(d.Mouvements[0]));
    }

    [Fact]
    public async Task Un_compte_limite_garde_sa_societe_meme_pour_un_etat_sans_critere_societe()
    {
        // La fiche d'un projet ne prend pas le critère Société : la société imposée reste appliquée et refuse le projet de l'autre société.
        var f = new FiltresEtat(Projet: P1) { EntiteImposee = Entites.Bbr };
        var r = f.Restreindre(CatalogueEtats.Trouver("fiche-projet")!);
        Assert.Equal(Entites.Bbr, r.Entite);
        var refus = await Assert.ThrowsAsync<RefusEtat>(() => Etat("fiche-projet", f with { Entite = Entites.Bbr }));
        Assert.Equal(RefusEntite.MessageProjet(Entites.Apt, Entites.Bbr), refus.Message);
        // Et pour un état de la liste : la société demandée est remplacée par la sienne.
        var g = new FiltresEtat(Entite: Entites.Apt) { EntiteImposee = Entites.Bbr }.Restreindre(CatalogueEtats.Trouver("liste-factures")!);
        Assert.Equal(Entites.Bbr, g.Entite);
        Assert.All(Lignes(await Etat("liste-factures", g, JeuNegoce())), l => Assert.Equal(Entites.Bbr, V(l, "entite")));
    }
}
