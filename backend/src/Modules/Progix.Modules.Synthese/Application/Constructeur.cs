using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;
using T = Progix.Modules.Synthese.Domain.TypesColonne;

namespace Progix.Modules.Synthese.Application;

/// <summary>Refus de calcul d'un état (filtre requis absent, client inconnu...), message prêt à afficher.</summary>
public sealed class RefusEtat(string message) : Exception(message);

/// <summary>Calcul des états de synthèse (décidés le 2026-12-17) à partir des contrats des autres modules.</summary>
public class Constructeur(Sources src)
{
    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Date de début des fiches (tout l'historique).</summary>
    private static readonly DateOnly Origine = new(2000, 1, 1);

    private static readonly IReadOnlyDictionary<string, string> Modes = new Dictionary<string, string>
    {
        ["virement"] = "Virement", ["cheque"] = "Chèque", ["especes"] = "Espèces", ["effet"] = "Effet",
    };

    private static readonly IReadOnlyDictionary<string, string> EtatsDevis = new Dictionary<string, string>
    {
        ["brouillon"] = "Brouillon", ["envoye"] = "Envoyé", ["expire"] = "Expiré", ["valide"] = "Validé", ["annule"] = "Rejeté", ["remplace"] = "Remplacé",
    };

    private static string Mode(string m) => Modes.GetValueOrDefault(m, m);

    /// <summary>Contexte d'un calcul : filtres, projets des deux sociétés et noms des clients.</summary>
    private sealed class Ctx(FiltresEtat f, DefinitionEtat def, IReadOnlyDictionary<Guid, ProjetSynthese> projets)
    {
        public FiltresEtat F { get; } = f;
        public DefinitionEtat Def { get; } = def;
        public IReadOnlyDictionary<Guid, ProjetSynthese> Projets { get; } = projets;
        public DateOnly Jour { get; } = Aujourdhui;
        public DateOnly Du => F.Du ?? new DateOnly(Jour.Year, 1, 1);
        public DateOnly Au => F.Au ?? Jour;
        public Dictionary<Guid, string> Noms { get; } = [];

        public ProjetSynthese? Projet(Guid? id) => id is { } x ? Projets.GetValueOrDefault(x) : null;

        public string Nom(Guid id) => Noms.GetValueOrDefault(id) ?? "";

        public string CodeProjet(Guid? id, string? defaut = null) => Projet(id)?.Code ?? defaut ?? "";

        /// <summary>Filtres client, projet et commercial appliqués à une pièce (la société est déjà filtrée par la source).</summary>
        public bool Retenu(Guid clientId, Guid? projetId)
        {
            if (F.Client is { } c && clientId != c) return false;
            if (F.Projet is { } p && projetId != p) return false;
            if (F.Commercial is { } co && Projet(projetId)?.CommercialId != co) return false;
            return true;
        }

        public bool RetenuProjet(ProjetSynthese p) =>
            (F.Client is not { } c || p.ClientId == c) && (F.Projet is not { } pr || p.Id == pr) && (F.Commercial is not { } co || p.CommercialId == co);
    }

    private static ColonneEtat Col(string cle, string titre, string type = T.Texte, double largeur = 1, bool total = false) => new(cle, titre, type, largeur, total);

    private static LigneEtat L(IDictionary<string, object?> v, string? lien = null, string? entite = null) => new(new Dictionary<string, object?>(v), lien, entite);

    private static string? LienProjet(Guid? id) => id is { } x && x != Guid.Empty ? $"/projets/{x}" : null;

    private static IndicateurEtat I(string libelle, string type, decimal? valeur, bool alerte = false) => new(libelle, type, valeur, alerte);

    /// <summary>Calcule un état.</summary>
    public async Task<EtatSynthese> ConstruireAsync(DefinitionEtat def, FiltresEtat f, CancellationToken ct)
    {
        if (def.Requis == "client" && f.Client is null) throw new RefusEtat("Choisissez un client pour établir sa fiche de synthèse.");
        if (def.Requis == "projet" && f.Projet is null) throw new RefusEtat("Choisissez un projet pour établir sa fiche de synthèse.");
        if (f.Du is { } du && f.Au is { } au && du > au) throw new RefusEtat("La date de début doit précéder la date de fin.");
        var ctx = new Ctx(f, def, await src.ProjetsParIdAsync(ct));
        var (indicateurs, sections) = def.Code switch
        {
            "fiche-client" => await FicheClient(ctx, ct),
            "fiche-projet" => await FicheProjet(ctx, ct),
            "projets" => await Projets(ctx, ct),
            "clients" => await Clients(ctx, ct),
            "reglements" => await Reglements(ctx, ct),
            "factures-non-reglees" => await NonReglees(ctx, ct),
            "effets-a-echoir" => await EffetsAEchoir(ctx, ct),
            "impayes" => await Impayes(ctx, ct),
            "balance-agee" => await Balance(ctx, ct),
            "livres-non-factures" => await LivresNonFactures(ctx, ct),
            "depenses-tresorerie" => await Depenses(ctx, ct),
            "chiffre-affaires" => await ChiffreAffaires(ctx, ct),
            "carnet" => await Carnet(ctx, ct),
            "devis" => await Devis(ctx, ct),
            "non-livres" => await NonLivres(ctx, ct),
            "avancement" => await Avancement(ctx, ct),
            _ => throw new RefusEtat("État inconnu."),
        };
        sections = sections.Select((s, i) => i == 0 ? Trier(s, f.Tri, f.Desc) : s).ToList();
        return new EtatSynthese(def.Code, Titre(def, ctx), def.Theme, f.Entite, await FiltresEnClair(def, ctx, ct), def.Paysage, indicateurs, sections);
    }

    private static string Titre(DefinitionEtat def, Ctx ctx) => def.Code switch
    {
        "fiche-client" => $"Fiche de synthèse : {ctx.Nom(ctx.F.Client!.Value)}",
        "fiche-projet" => $"Fiche de synthèse : projet {ctx.Projet(ctx.F.Projet)?.Code}",
        _ => def.Titre,
    };

    /// <summary>Tri d'une section par une de ses colonnes (texte sans tenir compte de la casse, nombres et dates dans leur ordre ; les vides d'abord).</summary>
    public static SectionEtat Trier(SectionEtat s, string? cle, bool desc)
    {
        if (string.IsNullOrEmpty(cle) || s.Colonnes.FirstOrDefault(c => c.Cle == cle) is not { } col) return s;
        IComparer<object?> comparateur = Comparer<object?>.Create((a, b) => (a, b) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string x, string y) => string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase),
            (DateOnly x, DateOnly y) => x.CompareTo(y),
            _ => Calculs.EnDecimal(a).CompareTo(Calculs.EnDecimal(b)),
        });
        var lignes = desc ? s.Lignes.OrderByDescending(l => l.Valeurs.GetValueOrDefault(col.Cle), comparateur).ToList()
            : s.Lignes.OrderBy(l => l.Valeurs.GetValueOrDefault(col.Cle), comparateur).ToList();
        return s with { Lignes = lignes };
    }

    private async Task<IReadOnlyList<string>> FiltresEnClair(DefinitionEtat def, Ctx ctx, CancellationToken ct)
    {
        var f = ctx.F;
        var r = new List<string>();
        if (def.Filtres.Contains("entite")) r.Add(f.Entite is null ? "Les deux sociétés" : $"Société : {CatalogueEtats.LibelleEntite(f.Entite)}");
        if (def.Filtres.Contains("periode")) r.Add($"Du {ctx.Du:dd/MM/yyyy} au {ctx.Au:dd/MM/yyyy}");
        if (f.Client is { } c && def.Code != "fiche-client")
        {
            await Nommer(ctx, [c], ct);
            r.Add($"Client : {ctx.Nom(c)}");
        }
        if (f.Projet is { } p && def.Code != "fiche-projet") r.Add($"Projet : {ctx.Projet(p)?.Code}");
        if (f.Commercial is { } co) r.Add($"Commercial : {ctx.Projets.Values.FirstOrDefault(x => x.CommercialId == co)?.CommercialNom ?? "inconnu"}");
        if (def.Choix is { } choix && (f.Choix ?? choix.Defaut) is { Length: > 0 } valeur && choix.Options.FirstOrDefault(o => o.Key == valeur) is { Key: not null } o)
            r.Add($"{choix.Libelle} : {o.Value}");
        return r;
    }

    private async Task Nommer(Ctx ctx, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var manquants = ids.Where(i => i != Guid.Empty && !ctx.Noms.ContainsKey(i)).Distinct().ToList();
        if (manquants.Count == 0) return;
        foreach (var (k, v) in await src.NomsAsync(manquants, ct)) ctx.Noms[k] = v;
    }

    // ---------------------------------------------------------------- Clients et projets

    private static readonly ColonneEtat[] ColonnesProjets =
    [
        Col("code", "Projet", T.Texte, 1.7), Col("libelle", "Libellé", T.Texte, 2.6), Col("client", "Client", T.Texte, 2.4), Col("entite", "Société", T.Entite, 0.9),
        Col("statut", "Statut", T.Texte, 1.3), Col("surface", "Surface (m²)", T.Surface, 1.2, true),
        Col("commande", "Devis validés TTC", T.Montant, 1.6, true), Col("facture", "Facturé TTC", T.Montant, 1.6, true),
        Col("encaisse", "Encaissé", T.Montant, 1.6, true), Col("reste", "Reste dû", T.Montant, 1.6, true),
    ];

    private async Task<List<(ProjetSynthese P, SituationProjet? S)>> ProjetsFiltres(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet)
            .Where(p => ctx.Def.Choix?.Libelle != "Statut" || string.IsNullOrEmpty(ctx.F.Choix) || p.Statut == ctx.F.Choix).ToList();
        var situations = await src.SituationsAsync(projets.Select(p => p.Id).ToList(), ct);
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        return projets.Select(p => (p, situations.GetValueOrDefault(p.Id))).ToList();
    }

    private static LigneEtat LigneProjet(Ctx ctx, ProjetSynthese p, SituationProjet? s) => L(new Dictionary<string, object?>
    {
        ["code"] = p.Code, ["libelle"] = p.Libelle, ["client"] = ctx.Nom(p.ClientId), ["entite"] = p.Entite,
        ["statut"] = p.StatutLibelle + (p.Bloque ? " (bloqué)" : ""), ["surface"] = p.Surface, ["commande"] = s?.CommandeTTC ?? 0, ["facture"] = s?.FactureTTC ?? 0,
        ["encaisse"] = s?.EncaisseTTC ?? 0, ["reste"] = s?.ResteDu ?? 0,
    }, LienProjet(p.Id), p.Entite);

    private static List<IndicateurEtat> IndicateursProjets(List<(ProjetSynthese P, SituationProjet? S)> l) =>
    [
        I("Projets", T.Entier, l.Count), I("Surface", T.Surface, l.Sum(x => x.P.Surface)), I("Devis validés TTC", T.Montant, l.Sum(x => x.S?.CommandeTTC ?? 0)),
        I("Facturé TTC", T.Montant, l.Sum(x => x.S?.FactureTTC ?? 0)), I("Encaissé", T.Montant, l.Sum(x => x.S?.EncaisseTTC ?? 0)),
        I("Reste dû", T.Montant, l.Sum(x => x.S?.ResteDu ?? 0), l.Sum(x => x.S?.ResteDu ?? 0) > 0),
    ];

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Projets(Ctx ctx, CancellationToken ct)
    {
        var l = await ProjetsFiltres(ctx, ct);
        return (IndicateursProjets(l), [new SectionEtat(null, ColonnesProjets, l.Select(x => LigneProjet(ctx, x.P, x.S)).ToList(), "Aucun projet pour ces filtres.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Clients(Ctx ctx, CancellationToken ct)
    {
        var l = await ProjetsFiltres(ctx, ct);
        var factures = Calculs.NonReglees((await src.FacturesAsync(ctx.F.Entite, ct)).Where(p => ctx.Retenu(p.ClientId, p.ProjetId)), ctx.Jour);
        var bons = Calculs.LivresNonFactures((await src.BonsAsync(ctx.F.Entite, ct)).Where(b => ctx.Retenu(b.ClientId, b.ProjetId)));
        var retours = (await src.ReglementsAsync(Origine, ctx.Jour, ctx.F.Entite, ct)).Where(r => r.RetourneImpaye && ctx.Retenu(r.ClientId, r.ProjetId)).ToList();
        var clients = l.Select(x => x.P.ClientId).Concat(factures.Select(o => o.ClientId)).Concat(bons.Select(b => b.ClientId)).Concat(retours.Select(r => r.ClientId))
            .Where(c => c != Guid.Empty).Distinct().ToList();
        await Nommer(ctx, clients, ct);
        var colonnes = new[]
        {
            Col("client", "Client", T.Texte, 3), Col("projets", "Projets", T.Entier, 0.8, true), Col("commande", "Devis validés TTC", T.Montant, 1.6, true),
            Col("facture", "Facturé TTC", T.Montant, 1.6, true), Col("encaisse", "Encaissé", T.Montant, 1.6, true), Col("reste", "Reste dû", T.Montant, 1.6, true),
            Col("nonReglees", "Factures non réglées", T.Montant, 1.6, true), Col("echu", "Dont échu", T.Montant, 1.5, true),
            Col("bl", "Livré non facturé TTC", T.Montant, 1.5, true), Col("impayes", "Impayés", T.Montant, 1.4, true),
        };
        var lignes = clients.Select(c =>
        {
            var siens = l.Where(x => x.P.ClientId == c).ToList();
            var fc = factures.Where(o => o.ClientId == c).ToList();
            return L(new Dictionary<string, object?>
            {
                ["client"] = ctx.Nom(c), ["projets"] = siens.Count, ["commande"] = siens.Sum(x => x.S?.CommandeTTC ?? 0), ["facture"] = siens.Sum(x => x.S?.FactureTTC ?? 0),
                ["encaisse"] = siens.Sum(x => x.S?.EncaisseTTC ?? 0), ["reste"] = siens.Sum(x => x.S?.ResteDu ?? 0), ["nonReglees"] = fc.Sum(x => x.Reste),
                ["echu"] = fc.Where(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0).Sum(x => x.Reste),
                ["bl"] = bons.Where(b => b.ClientId == c).Sum(x => x.MontantTTC), ["impayes"] = retours.Where(r => r.ClientId == c).Sum(r => r.Montant),
            }, $"/synthese/fiche-client?client={c}");
        }).OrderBy(x => x.Valeurs["client"] as string, StringComparer.CurrentCultureIgnoreCase).ToList();
        return (
        [
            I("Clients", T.Entier, lignes.Count), I("Reste dû", T.Montant, lignes.Sum(x => Calculs.EnDecimal(x.Valeurs["reste"]))),
            I("Factures non réglées", T.Montant, factures.Sum(x => x.Reste)),
            I("Dont échu", T.Montant, factures.Where(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0).Sum(x => x.Reste), true),
            I("Livré non facturé TTC", T.Montant, bons.Sum(b => b.MontantTTC)),
            I("Chèques et effets retournés", T.Montant, retours.Sum(r => r.Montant), retours.Count > 0),
        ], [new SectionEtat(null, colonnes, lignes, "Aucun client pour ces filtres.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> FicheClient(Ctx ctx, CancellationToken ct)
    {
        var id = ctx.F.Client!.Value;
        if (await src.ClientAsync(id, ct) is null) throw new RefusEtat("Client introuvable.");
        await Nommer(ctx, [id], ct);
        var l = await ProjetsFiltres(ctx, ct);
        var factures = Calculs.NonReglees((await src.FacturesAsync(ctx.F.Entite, ct)).Where(p => p.ClientId == id), ctx.Jour);
        var bons = Calculs.LivresNonFactures((await src.BonsAsync(ctx.F.Entite, ct)).Where(b => b.ClientId == id));
        var tous = (await src.ReglementsAsync(Origine, ctx.Jour, ctx.F.Entite, ct)).Where(r => r.ClientId == id).ToList();
        var reglements = tous.Where(r => !r.Annule).OrderByDescending(r => r.Date).ToList();
        var retours = tous.Where(r => r.RetourneImpaye).OrderByDescending(r => r.RetourneLe).ToList();
        var devis = (await src.DevisAsync(l.Select(x => x.P.Id).ToList(), ct)).Where(d => d.Etat != "remplace").OrderByDescending(d => d.DateDevis).ToList();

        var indicateurs = IndicateursProjets(l);
        indicateurs.AddRange(
        [
            I("Factures non réglées", T.Montant, factures.Sum(x => x.Reste)),
            I("Dont échu", T.Montant, factures.Where(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0).Sum(x => x.Reste), factures.Any(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0)),
            I("Livré non facturé TTC", T.Montant, bons.Sum(x => x.MontantTTC)),
            I("Chèques et effets retournés", T.Montant, retours.Sum(r => r.Montant), retours.Count > 0),
        ]);
        if (reglements.FirstOrDefault(r => !r.Remboursement) is { } dernier)
            indicateurs.Add(new IndicateurEtat($"Dernier règlement le {dernier.Date:dd/MM/yyyy}", T.Montant, dernier.Montant));

        return (indicateurs,
        [
            new SectionEtat("Projets", ColonnesProjets.Where(c => c.Cle != "client").ToArray(), l.Select(x => LigneProjet(ctx, x.P, x.S)).ToList(), "Aucun projet."),
            SectionFactures("Factures non réglées", ctx, factures, avecClient: false),
            SectionBons("Livré non facturé", ctx, bons, avecClient: false),
            SectionReglements("Règlements reçus", ctx, reglements, avecClient: false),
            SectionRetours("Chèques et effets retournés", ctx, retours, avecClient: false),
            SectionDevis("Devis", ctx, devis, avecClient: false),
        ]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> FicheProjet(Ctx ctx, CancellationToken ct)
    {
        var p = ctx.Projet(ctx.F.Projet) ?? throw new RefusEtat("Projet introuvable.");
        await Nommer(ctx, [p.ClientId], ct);
        var s = (await src.SituationsAsync([p.Id], ct)).GetValueOrDefault(p.Id);
        var factures = (await src.FacturesAsync(null, ct)).Where(x => x.ProjetId == p.Id).OrderByDescending(x => x.Date).ThenByDescending(x => x.Numero).ToList();
        var bonsProjet = (await src.BonsAsync(null, ct)).Where(b => b.ProjetId == p.Id).ToList();
        var tous = (await src.ReglementsAsync(Origine, ctx.Jour, null, ct)).Where(r => r.ProjetId == p.Id).ToList();
        var devis = (await src.DevisAsync([p.Id], ct)).OrderByDescending(d => d.Numero).ThenByDescending(d => d.Version).ToList();
        var commande = (await src.CommandesAsync([p.Id], ct)).GetValueOrDefault(p.Id);
        var depenses = (await src.DepensesAsync(Origine, ctx.Jour, null, ct)).Where(d => d.ProjetId == p.Id).OrderByDescending(d => d.Date).ToList();
        var livrees = bonsProjet.SelectMany(b => b.Dalles).ToHashSet();
        var factureHT = factures.Sum(f => f.NetHT - f.AvoirsHT);

        var infos = new SectionEtat("Informations", [Col("rubrique", "Rubrique", T.Texte, 1), Col("valeur", "Valeur", T.Texte, 3)],
        new (string, string?)[]
        {
            ("Projet", $"{p.Code} · {p.Libelle}"), ("Client", ctx.Nom(p.ClientId)), ("Société", CatalogueEtats.LibelleEntite(p.Entite)),
            ("Type de construction", p.TypeLabel), ("Ville", p.Ville), ("Commercial", p.CommercialNom), ("Statut", p.StatutLibelle + (p.Bloque ? " (bloqué)" : "")),
            ("Créé le", p.DateCreation.ToString("dd/MM/yyyy")),
            ("Commandé HT", commande is null ? null : Exports.Texte(commande.NetHT, T.Montant) + " DH"),
            ("Livré HT", Exports.Texte(bonsProjet.Sum(b => b.MontantHT), T.Montant) + " DH"),
            ("Facturé HT (avoirs déduits)", Exports.Texte(factureHT, T.Montant) + " DH"),
        }.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => L(new Dictionary<string, object?> { ["rubrique"] = x.Item1, ["valeur"] = x.Item2 })).ToList());

        var dalles = new SectionEtat("Dalles et avancement",
        [
            Col("reference", "Dalle", T.Texte, 1.6), Col("emplacement", "Emplacement", T.Texte, 2.4), Col("surface", "Surface (m²)", T.Surface, 1.1, true),
            Col("etapes", "Étapes faites", T.Texte, 1), Col("avancement", "Avancement", T.Pourcentage, 1), Col("courante", "Étape à faire", T.Texte, 2.2),
            Col("commandee", "Commandée", T.Texte, 0.9), Col("livree", "Livrée", T.Texte, 0.8),
        ], p.Dalles.Select(z => L(new Dictionary<string, object?>
        {
            ["reference"] = z.Reference, ["emplacement"] = z.Emplacement, ["surface"] = z.Surface, ["etapes"] = $"{z.EtapesFaites} / {z.EtapesTotal}",
            ["avancement"] = Calculs.Avancement([z]), ["courante"] = z.EtapeCourante ?? "Terminée",
            ["commandee"] = commande?.PrixNet.ContainsKey(z.Id) == true ? "Oui" : "", ["livree"] = livrees.Contains(z.Id) ? "Oui" : "",
        })).ToList(), "Aucune dalle.");

        var sectionFactures = new SectionEtat("Factures",
        [
            Col("numero", "Facture", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("echeance", "Échéance", T.Date, 1), Col("statut", "Statut", T.Texte, 1),
            Col("ttc", "Montant TTC", T.Montant, 1.4, true), Col("avoirs", "Avoirs TTC", T.Montant, 1.3, true), Col("regle", "Réglé", T.Montant, 1.4, true),
            Col("effets", "Effets non échus", T.Montant, 1.3, true), Col("reste", "Reste TTC", T.Montant, 1.4, true),
        ], factures.Select(f => L(new Dictionary<string, object?>
        {
            ["numero"] = f.Numero, ["date"] = f.Date, ["echeance"] = f.Echeance, ["statut"] = Calculs.Statut(f, ctx.Jour), ["ttc"] = f.TotalTTC, ["avoirs"] = f.AvoirsTTC,
            ["regle"] = f.Regle, ["effets"] = f.EffetsEnAttente, ["reste"] = f.Annulee ? 0m : Math.Max(0, f.Reste),
        }, null, f.Entite)).ToList(), "Aucune facture.");

        var sectionDepenses = new SectionEtat("Dépenses du projet",
        [
            Col("date", "Date", T.Date, 1), Col("libelle", "Libellé", T.Texte, 3), Col("categorie", "Catégorie", T.Texte, 1.8), Col("dalle", "Dalle", T.Texte, 1.6),
            Col("mode", "Mode", T.Texte, 1), Col("montant", "Montant", T.Montant, 1.4, true),
        ], depenses.Select(d => L(new Dictionary<string, object?>
        {
            ["date"] = d.Date, ["libelle"] = d.Libelle, ["categorie"] = d.Categorie ?? "Sans catégorie", ["dalle"] = d.DalleReference, ["mode"] = Mode(d.Mode), ["montant"] = d.Montant,
        }, null, d.Entite)).ToList(), "Aucune dépense.");

        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            I("Surface", T.Surface, p.Surface), I("Dalles terminées", T.Entier, p.Dalles.Count(z => z.Terminee)), I("Avancement", T.Pourcentage, Calculs.Avancement(p.Dalles)),
            I("Devis validés TTC", T.Montant, s?.CommandeTTC ?? 0), I("Facturé TTC", T.Montant, s?.FactureTTC ?? 0), I("Encaissé", T.Montant, s?.EncaisseTTC ?? 0),
            I("Reste dû", T.Montant, s?.ResteDu ?? 0, (s?.ResteDu ?? 0) > 0), I("Reste à facturer", T.Montant, s?.ResteAFacturer ?? 0),
            I("Effets non échus", T.Montant, s?.EffetsEnAttente ?? 0), I("Dépenses", T.Montant, s?.Depenses ?? 0),
        ];
        return (indicateurs,
        [
            infos, dalles,
            SectionDevis("Devis", ctx, devis, avecClient: false),
            sectionFactures,
            SectionBons("Livré non facturé", ctx, Calculs.LivresNonFactures(bonsProjet), avecClient: false),
            SectionReglements("Règlements reçus", ctx, tous.Where(r => !r.Annule).OrderByDescending(r => r.Date).ToList(), avecClient: false),
            SectionRetours("Chèques et effets retournés", ctx, tous.Where(r => r.RetourneImpaye).ToList(), avecClient: false),
            sectionDepenses,
        ]);
    }

    // ---------------------------------------------------------------- Sections communes

    private static SectionEtat SectionFactures(string? titre, Ctx ctx, IEnumerable<FactureSynthese> factures, bool avecClient = true) => new(titre,
    [
        Col("numero", "Facture", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("echeance", "Échéance", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("retard", "Retard", T.Jours, 0.9),
        Col("du", "Dû TTC", T.Montant, 1.4, true), Col("regle", "Réglé", T.Montant, 1.4, true), Col("effets", "Dont effets non échus", T.Montant, 1.4, true),
        Col("reste", "Reste TTC", T.Montant, 1.5, true),
    ], factures.Select(p => L(new Dictionary<string, object?>
    {
        ["numero"] = p.Numero, ["date"] = p.Date, ["echeance"] = p.Echeance, ["client"] = ctx.Nom(p.ClientId) is { Length: > 0 } n ? n : p.ClientNom,
        ["projet"] = ctx.CodeProjet(p.ProjetId, p.ProjetCode), ["entite"] = p.Entite, ["retard"] = Calculs.Retard(p.Echeance, ctx.Jour),
        ["du"] = p.TotalTTC - p.AvoirsTTC, ["regle"] = p.Regle, ["effets"] = p.EffetsEnAttente, ["reste"] = p.Reste,
    }, LienProjet(p.ProjetId), p.Entite)).ToList(), "Aucune facture non réglée.");

    private static SectionEtat SectionBons(string? titre, Ctx ctx, IEnumerable<BonSynthese> bons, bool avecClient = true) => new(titre,
    [
        Col("numero", "Bon", T.Texte, 1.6), Col("date", "Livré le", T.Date, 1), Col("age", "Âge", T.Jours, 0.8),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("dalles", "Dalles", T.Entier, 0.7, true),
        Col("surface", "Surface (m²)", T.Surface, 1.1, true), Col("ht", "Valeur HT", T.Montant, 1.4, true), Col("ttc", "Valeur TTC", T.Montant, 1.4, true),
    ], bons.Select(b => L(new Dictionary<string, object?>
    {
        ["numero"] = b.Numero, ["date"] = b.Date, ["age"] = Calculs.Age(b.Date, ctx.Jour), ["client"] = ctx.Nom(b.ClientId), ["projet"] = ctx.CodeProjet(b.ProjetId),
        ["entite"] = b.Entite, ["dalles"] = b.Dalles.Count, ["surface"] = b.Surface, ["ht"] = b.MontantHT, ["ttc"] = b.MontantTTC,
    }, LienProjet(b.ProjetId), b.Entite)).ToList(), "Aucun bon livré non facturé.");

    private static SectionEtat SectionReglements(string? titre, Ctx ctx, IEnumerable<ReglementSynthese> reglements, bool avecClient = true) => new(titre,
    [
        Col("date", "Date", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.6)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("mode", "Mode", T.Texte, 1.2), Col("reference", "Référence", T.Texte, 1.3),
        Col("recu", "Reçu", T.Texte, 1.4), Col("echeance", "Échéance de l'effet", T.Date, 1.1), Col("montant", "Montant", T.Montant, 1.5, true),
    ], reglements.Select(r => L(new Dictionary<string, object?>
    {
        ["date"] = r.Date, ["client"] = ctx.Nom(r.ClientId) is { Length: > 0 } n ? n : r.ClientNom, ["projet"] = ctx.CodeProjet(r.ProjetId, r.ProjetCode), ["entite"] = r.Entite,
        ["mode"] = Mode(r.Mode) + (r.Remboursement ? " (remboursement)" : r.EnAttente(ctx.Jour) ? " (non échu)" : ""), ["reference"] = r.Reference, ["recu"] = r.NumeroRecu,
        ["echeance"] = r.EcheanceEffet, ["montant"] = r.Signe,
    }, LienProjet(r.ProjetId), r.Entite)).ToList(), "Aucun règlement.");

    private static SectionEtat SectionRetours(string? titre, Ctx ctx, IEnumerable<ReglementSynthese> retours, bool avecClient = true) => new(titre,
    [
        Col("retourneLe", "Retourné le", T.Date, 1), Col("date", "Reçu le", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("mode", "Mode", T.Texte, 0.9), Col("reference", "Numéro", T.Texte, 1.2),
        Col("banque", "Banque", T.Texte, 1.3), Col("motif", "Motif", T.Texte, 2.4), Col("montant", "Montant", T.Montant, 1.4, true),
    ], retours.Select(r => L(new Dictionary<string, object?>
    {
        ["retourneLe"] = r.RetourneLe, ["date"] = r.Date, ["client"] = ctx.Nom(r.ClientId) is { Length: > 0 } n ? n : r.ClientNom,
        ["projet"] = ctx.CodeProjet(r.ProjetId, r.ProjetCode), ["entite"] = r.Entite, ["mode"] = Mode(r.Mode), ["reference"] = r.Reference, ["banque"] = r.Banque,
        ["motif"] = r.Motif, ["montant"] = r.Montant,
    }, LienProjet(r.ProjetId), r.Entite)).ToList(), "Aucun chèque ni effet retourné.");

    private static SectionEtat SectionDevis(string? titre, Ctx ctx, IEnumerable<DevisSynthese> devis, bool avecClient = true) => new(titre,
    [
        Col("numero", "Devis", T.Texte, 1.8),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.2)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("commercial", "Commercial", T.Texte, 1.4),
        Col("etat", "État", T.Texte, 1), Col("dateDevis", "Date", T.Date, 1), Col("envoye", "Remis le", T.Date, 1), Col("valide", "Validé le", T.Date, 1),
        Col("ht", "Montant HT", T.Montant, 1.4, true), Col("ttc", "Montant TTC", T.Montant, 1.4, true),
    ], devis.Select(d =>
    {
        var p = ctx.Projet(d.ProjetId);
        return L(new Dictionary<string, object?>
        {
            ["numero"] = (d.Version > 1 ? $"{d.Numero} v{d.Version}" : d.Numero) + (string.IsNullOrWhiteSpace(d.Variante) ? "" : $" ({d.Variante})"),
            ["client"] = p is null ? null : ctx.Nom(p.ClientId), ["projet"] = p?.Code, ["entite"] = d.Entite, ["commercial"] = d.CommercialNom ?? p?.CommercialNom,
            ["etat"] = EtatsDevis.GetValueOrDefault(d.Etat, d.Etat), ["dateDevis"] = d.DateDevis,
            ["envoye"] = d.EnvoyeLe is { } e ? DateOnly.FromDateTime(e) : null, ["valide"] = d.ValideLe is { } v ? DateOnly.FromDateTime(v) : null,
            ["ht"] = d.NetHT, ["ttc"] = d.TotalTTC,
        }, LienProjet(d.ProjetId), d.Entite);
    }).ToList(), "Aucun devis.");

    // ---------------------------------------------------------------- Facturation et règlements

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Reglements(Ctx ctx, CancellationToken ct)
    {
        var liste = (await src.ReglementsAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct))
            .Where(r => !r.Annule && ctx.Retenu(r.ClientId, r.ProjetId) && (string.IsNullOrEmpty(ctx.F.Choix) || r.Mode == ctx.F.Choix)).ToList();
        await Nommer(ctx, liste.Select(r => r.ClientId), ct);
        var recus = liste.Where(r => !r.Remboursement).ToList();
        var indicateurs = new List<IndicateurEtat>
        {
            I("Règlements", T.Entier, recus.Count), I("Total reçu", T.Montant, recus.Sum(r => r.Montant)),
            I("Remboursements", T.Montant, liste.Where(r => r.Remboursement).Sum(r => r.Montant)), I("Net", T.Montant, liste.Sum(r => r.Signe)),
            I("Dont effets non échus", T.Montant, liste.Where(r => r.EnAttente(ctx.Jour)).Sum(r => r.Montant)),
        };
        var parMode = new SectionEtat("Par mode de paiement", [Col("mode", "Mode", T.Texte, 2), Col("nombre", "Règlements", T.Entier, 1, true), Col("montant", "Montant net", T.Montant, 1.5, true)],
            liste.GroupBy(r => r.Mode).OrderByDescending(g => g.Sum(r => r.Signe))
                .Select(g => L(new Dictionary<string, object?> { ["mode"] = Mode(g.Key), ["nombre"] = g.Count(), ["montant"] = g.Sum(r => r.Signe) })).ToList());
        var parMois = new SectionEtat("Par mois", [Col("mois", "Mois", T.Texte, 2), Col("nombre", "Règlements", T.Entier, 1, true), Col("montant", "Montant net", T.Montant, 1.5, true)],
            liste.GroupBy(r => new DateOnly(r.Date.Year, r.Date.Month, 1)).OrderBy(g => g.Key)
                .Select(g => L(new Dictionary<string, object?> { ["mois"] = Mois(g.Key), ["nombre"] = g.Count(), ["montant"] = g.Sum(r => r.Signe) })).ToList());
        return (indicateurs, [SectionReglements(null, ctx, liste), parMode, parMois]);
    }

    private static string Mois(DateOnly d)
    {
        var s = d.ToString("MMMM yyyy", new System.Globalization.CultureInfo("fr-FR"));
        return char.ToUpper(s[0]) + s[1..];
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> NonReglees(Ctx ctx, CancellationToken ct)
    {
        var factures = Calculs.NonReglees((await src.FacturesAsync(ctx.F.Entite, ct)).Where(p => ctx.Retenu(p.ClientId, p.ProjetId)), ctx.Jour, ctx.F.Choix);
        await Nommer(ctx, factures.Select(p => p.ClientId), ct);
        var echues = factures.Where(p => Calculs.Retard(p.Echeance, ctx.Jour) > 0).ToList();
        return (
        [
            I("Factures", T.Entier, factures.Count), I("Reste dû TTC", T.Montant, factures.Sum(p => p.Reste)),
            I("Échues", T.Entier, echues.Count, echues.Count > 0), I("Montant échu", T.Montant, echues.Sum(p => p.Reste), echues.Count > 0),
            I("Dont effets non échus", T.Montant, factures.Sum(p => p.EffetsEnAttente)),
            I("Retard moyen des échues", T.Jours, echues.Count == 0 ? null : Math.Round((decimal)echues.Average(p => Calculs.Retard(p.Echeance, ctx.Jour)), 0)),
        ], [SectionFactures(null, ctx, factures)]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> EffetsAEchoir(Ctx ctx, CancellationToken ct)
    {
        var effets = (await src.ReglementsAsync(Origine, ctx.Jour, ctx.F.Entite, ct))
            .Where(r => r.EnAttente(ctx.Jour) && ctx.Retenu(r.ClientId, r.ProjetId)).OrderBy(r => r.EcheanceEffet).ToList();
        await Nommer(ctx, effets.Select(r => r.ClientId), ct);
        var colonnes = new[]
        {
            Col("echeance", "Échéance", T.Date, 1), Col("dans", "Dans", T.Jours, 0.8), Col("date", "Reçu le", T.Date, 1), Col("client", "Client", T.Texte, 2.6),
            Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("reference", "Numéro de l'effet", T.Texte, 1.4), Col("banque", "Banque", T.Texte, 1.4),
            Col("montant", "Montant", T.Montant, 1.5, true),
        };
        var lignes = effets.Select(r => L(new Dictionary<string, object?>
        {
            ["echeance"] = r.EcheanceEffet, ["dans"] = r.EcheanceEffet is { } e ? e.DayNumber - ctx.Jour.DayNumber : null, ["date"] = r.Date,
            ["client"] = ctx.Nom(r.ClientId) is { Length: > 0 } n ? n : r.ClientNom, ["projet"] = ctx.CodeProjet(r.ProjetId, r.ProjetCode), ["entite"] = r.Entite,
            ["reference"] = r.Reference, ["banque"] = r.Banque, ["montant"] = r.Montant,
        }, LienProjet(r.ProjetId), r.Entite)).ToList();
        var dans30 = effets.Where(r => r.EcheanceEffet is { } e && e.DayNumber - ctx.Jour.DayNumber <= 30).ToList();
        return (
        [
            I("Effets à échoir", T.Entier, effets.Count), I("Montant", T.Montant, effets.Sum(r => r.Montant)),
            I("Échéance dans 30 jours", T.Montant, dans30.Sum(r => r.Montant)),
        ], [new SectionEtat(null, colonnes, lignes, "Aucun effet à échoir.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Impayes(Ctx ctx, CancellationToken ct)
    {
        // Un retour se date du jour où la banque l'a rejeté : le règlement peut avoir été reçu avant la période.
        var retours = (await src.ReglementsAsync(Origine, ctx.Jour, ctx.F.Entite, ct))
            .Where(r => r.RetourneImpaye && ctx.Retenu(r.ClientId, r.ProjetId) && (r.RetourneLe ?? r.Date) >= ctx.Du && (r.RetourneLe ?? r.Date) <= ctx.Au)
            .OrderByDescending(r => r.RetourneLe).ToList();
        await Nommer(ctx, retours.Select(r => r.ClientId), ct);
        var parClient = new SectionEtat("Par client", [Col("client", "Client", T.Texte, 3), Col("nombre", "Retours", T.Entier, 1, true), Col("montant", "Montant", T.Montant, 1.5, true)],
            retours.GroupBy(r => r.ClientId).Select(g => L(new Dictionary<string, object?>
            {
                ["client"] = ctx.Nom(g.Key) is { Length: > 0 } n ? n : g.First().ClientNom, ["nombre"] = g.Count(), ["montant"] = g.Sum(r => r.Montant),
            }, $"/synthese/fiche-client?client={g.Key}")).OrderByDescending(l => (decimal)l.Valeurs["montant"]!).ToList());
        return (
        [
            I("Retours", T.Entier, retours.Count, retours.Count > 0), I("Montant retourné", T.Montant, retours.Sum(r => r.Montant), retours.Count > 0),
            I("Chèques", T.Montant, retours.Where(r => r.Mode == "cheque").Sum(r => r.Montant)), I("Effets", T.Montant, retours.Where(r => r.Mode == "effet").Sum(r => r.Montant)),
            I("Clients concernés", T.Entier, retours.Select(r => r.ClientId).Distinct().Count()),
        ], [SectionRetours(null, ctx, retours), parClient]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Balance(Ctx ctx, CancellationToken ct)
    {
        var factures = Calculs.NonReglees((await src.FacturesAsync(ctx.F.Entite, ct)).Where(p => ctx.Retenu(p.ClientId, p.ProjetId)), ctx.Jour);
        var bons = Calculs.LivresNonFactures((await src.BonsAsync(ctx.F.Entite, ct)).Where(b => ctx.Retenu(b.ClientId, b.ProjetId)));
        await Nommer(ctx, factures.Select(p => p.ClientId).Concat(bons.Select(b => b.ClientId)), ct);
        var colonnes = new List<ColonneEtat> { Col("client", "Client", T.Texte, 2.8), Col("entite", "Société", T.Entite, 0.9) };
        colonnes.AddRange(Calculs.Tranches.Select(t => Col(t.Cle, t.Libelle, T.Montant, 1.3, true)));
        colonnes.AddRange([Col("total", "Total factures", T.Montant, 1.4, true), Col("echu", "Dont échu", T.Montant, 1.3, true), Col("bl", "BL non facturés TTC", T.Montant, 1.3, true)]);
        var cles = factures.Select(f => (f.ClientId, f.Entite)).Concat(bons.Select(b => (b.ClientId, b.Entite))).Distinct().ToList();
        var lignes = cles.Select(k =>
        {
            var siennes = factures.Where(f => f.ClientId == k.ClientId && f.Entite == k.Entite).ToList();
            var v = new Dictionary<string, object?> { ["client"] = ctx.Nom(k.ClientId) is { Length: > 0 } n ? n : siennes.FirstOrDefault()?.ClientNom ?? "", ["entite"] = k.Entite };
            foreach (var t in Calculs.Tranches) v[t.Cle] = 0m;
            foreach (var f in siennes) { var cle = Calculs.Tranches[Calculs.Tranche(Calculs.Age(f.Date, ctx.Jour))].Cle; v[cle] = (decimal)v[cle]! + f.Reste; }
            v["total"] = siennes.Sum(f => f.Reste);
            v["echu"] = siennes.Where(f => Calculs.Retard(f.Echeance, ctx.Jour) > 0).Sum(f => f.Reste);
            v["bl"] = bons.Where(b => b.ClientId == k.ClientId && b.Entite == k.Entite).Sum(b => b.MontantTTC);
            return L(v, $"/synthese/fiche-client?client={k.ClientId}", k.Entite);
        }).OrderByDescending(l => (decimal)l.Valeurs["total"]!).ToList();
        return (
        [
            I("Clients", T.Entier, lignes.Select(l => l.Valeurs["client"]).Distinct().Count()), I("Total des factures dues", T.Montant, factures.Sum(p => p.Reste)),
            I("Échu", T.Montant, factures.Where(p => Calculs.Retard(p.Echeance, ctx.Jour) > 0).Sum(p => p.Reste), true),
            I("Plus de 60 jours", T.Montant, factures.Where(p => Calculs.Age(p.Date, ctx.Jour) >= 60).Sum(p => p.Reste), true),
            I("BL non facturés TTC", T.Montant, bons.Sum(b => b.MontantTTC)),
        ], [new SectionEtat(null, colonnes, lignes, "Aucune créance.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> LivresNonFactures(Ctx ctx, CancellationToken ct)
    {
        var bons = Calculs.LivresNonFactures((await src.BonsAsync(ctx.F.Entite, ct)).Where(p => ctx.Retenu(p.ClientId, p.ProjetId)));
        await Nommer(ctx, bons.Select(p => p.ClientId), ct);
        var parProjet = new SectionEtat("Par projet",
            [Col("projet", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.6), Col("client", "Client", T.Texte, 2.4), Col("entite", "Société", T.Entite, 0.9),
             Col("bons", "Bons", T.Entier, 0.8, true), Col("ht", "Valeur HT", T.Montant, 1.5, true), Col("ttc", "Valeur TTC", T.Montant, 1.5, true)],
            bons.GroupBy(b => b.ProjetId).Select(g => L(new Dictionary<string, object?>
            {
                ["projet"] = ctx.CodeProjet(g.Key), ["libelle"] = ctx.Projet(g.Key)?.Libelle, ["client"] = ctx.Nom(g.First().ClientId),
                ["entite"] = g.First().Entite, ["bons"] = g.Count(), ["ht"] = g.Sum(b => b.MontantHT), ["ttc"] = g.Sum(b => b.MontantTTC),
            }, LienProjet(g.Key), g.First().Entite)).ToList());
        return (
        [
            I("Bons non facturés", T.Entier, bons.Count), I("Valeur HT", T.Montant, bons.Sum(b => b.MontantHT)), I("Valeur TTC", T.Montant, bons.Sum(b => b.MontantTTC)),
            I("Projets concernés", T.Entier, bons.Select(b => b.ProjetId).Distinct().Count()),
            I("Plus de 30 jours (TTC)", T.Montant, bons.Where(b => Calculs.Age(b.Date, ctx.Jour) > 30).Sum(b => b.MontantTTC), bons.Any(b => Calculs.Age(b.Date, ctx.Jour) > 30)),
        ], [SectionBons(null, ctx, bons), parProjet]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Depenses(Ctx ctx, CancellationToken ct)
    {
        var depenses = (await src.DepensesAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(d => ctx.F.Projet is not { } p || d.ProjetId == p).ToList();
        var reglements = (await src.ReglementsAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(r => !r.Annule && (ctx.F.Projet is not { } p || r.ProjetId == p)).ToList();
        // Encaissé de la trésorerie : remboursements déduits, effets comptés à leur échéance seulement.
        var encaisse = reglements.Where(r => !r.EnAttente(ctx.Jour)).Sum(r => r.Signe);
        var colonnes = new[]
        {
            Col("date", "Date", T.Date, 1), Col("libelle", "Libellé", T.Texte, 3), Col("categorie", "Catégorie", T.Texte, 1.8), Col("projet", "Projet ou dalle", T.Texte, 2),
            Col("entite", "Société", T.Entite, 0.9), Col("mode", "Mode", T.Texte, 1), Col("montant", "Montant", T.Montant, 1.5, true),
        };
        var lignes = depenses.Select(d => L(new Dictionary<string, object?>
        {
            ["date"] = d.Date, ["libelle"] = d.Libelle, ["categorie"] = d.Categorie ?? "Sans catégorie", ["projet"] = d.DalleReference ?? d.ProjetCode ?? "Dépense générale",
            ["entite"] = d.Entite, ["mode"] = Mode(d.Mode), ["montant"] = d.Montant,
        }, LienProjet(d.ProjetId), d.Entite)).ToList();
        var parCategorie = new SectionEtat("Par catégorie", [Col("categorie", "Catégorie", T.Texte, 3), Col("nombre", "Dépenses", T.Entier, 1, true), Col("montant", "Montant", T.Montant, 1.5, true)],
            depenses.GroupBy(d => d.Categorie ?? "Sans catégorie").OrderByDescending(g => g.Sum(d => d.Montant))
                .Select(g => L(new Dictionary<string, object?> { ["categorie"] = g.Key, ["nombre"] = g.Count(), ["montant"] = g.Sum(d => d.Montant) })).ToList());
        var parProjet = new SectionEtat("Par projet", [Col("projet", "Projet", T.Texte, 3), Col("nombre", "Dépenses", T.Entier, 1, true), Col("montant", "Montant", T.Montant, 1.5, true)],
            depenses.GroupBy(d => d.ProjetCode ?? "Dépenses générales").OrderByDescending(g => g.Sum(d => d.Montant))
                .Select(g => L(new Dictionary<string, object?> { ["projet"] = g.Key, ["nombre"] = g.Count(), ["montant"] = g.Sum(d => d.Montant) })).ToList());
        var parMois = new SectionEtat("Trésorerie par mois",
            [Col("mois", "Mois", T.Texte, 2), Col("encaisse", "Encaissé", T.Montant, 1.5, true), Col("depenses", "Dépenses", T.Montant, 1.5, true), Col("solde", "Solde", T.Montant, 1.5, true)],
            reglements.Where(r => !r.EnAttente(ctx.Jour)).Select(r => new DateOnly(r.Date.Year, r.Date.Month, 1))
                .Concat(depenses.Select(d => new DateOnly(d.Date.Year, d.Date.Month, 1))).Distinct().OrderBy(m => m).Select(m =>
                {
                    var e = reglements.Where(r => !r.EnAttente(ctx.Jour) && r.Date.Year == m.Year && r.Date.Month == m.Month).Sum(r => r.Signe);
                    var d = depenses.Where(x => x.Date.Year == m.Year && x.Date.Month == m.Month).Sum(x => x.Montant);
                    return L(new Dictionary<string, object?> { ["mois"] = Mois(m), ["encaisse"] = e, ["depenses"] = d, ["solde"] = e - d });
                }).ToList());
        var total = depenses.Sum(d => d.Montant);
        return (
        [
            I("Encaissé (règlements des clients)", T.Montant, encaisse), I("Dépenses", T.Montant, total), I("Solde", T.Montant, encaisse - total, encaisse - total < 0),
            I("Dépenses générales", T.Montant, depenses.Where(d => d.ProjetId is null).Sum(d => d.Montant)),
            I("Dépenses des projets", T.Montant, depenses.Where(d => d.ProjetId is not null).Sum(d => d.Montant)),
        ], [new SectionEtat("Dépenses", colonnes, lignes, "Aucune dépense sur la période."), parMois, parCategorie, parProjet]);
    }

    // ---------------------------------------------------------------- Commercial

    /// <summary>Ligne de chiffre d'affaires : une facture (positive) ou un avoir non annulé (négatif), daté de la période.</summary>
    private sealed record LigneCA(DateOnly Date, string Numero, bool Avoir, Guid ClientId, string ClientNom, Guid ProjetId, string ProjetCode, string Entite, decimal HT, decimal TTC);

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> ChiffreAffaires(Ctx ctx, CancellationToken ct)
    {
        var factures = (await src.FacturesAsync(ctx.F.Entite, ct)).Where(f => ctx.Retenu(f.ClientId, f.ProjetId)).ToList();
        var lignes = factures.Where(f => f.Date >= ctx.Du && f.Date <= ctx.Au)
            .Select(f => new LigneCA(f.Date, f.Numero, false, f.ClientId, f.ClientNom, f.ProjetId, f.ProjetCode, f.Entite, f.NetHT, f.TotalTTC))
            .Concat(factures.SelectMany(f => f.Avoirs.Where(a => !a.Annule && a.Date >= ctx.Du && a.Date <= ctx.Au)
                .Select(a => new LigneCA(a.Date, a.Numero, true, f.ClientId, f.ClientNom, f.ProjetId, f.ProjetCode, f.Entite, -a.MontantHT, -a.TotalTTC))))
            .OrderBy(l => l.Date).ThenBy(l => l.Numero).ToList();
        await Nommer(ctx, lignes.Select(l => l.ClientId), ct);
        string Client(LigneCA l) => ctx.Nom(l.ClientId) is { Length: > 0 } n ? n : l.ClientNom;
        string Commercial(LigneCA l) => ctx.Projet(l.ProjetId)?.CommercialNom ?? "Sans commercial";
        var regroupement = ctx.F.Choix ?? "piece";
        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            I("Chiffre d'affaires HT", T.Montant, lignes.Sum(l => l.HT)), I("Chiffre d'affaires TTC", T.Montant, lignes.Sum(l => l.TTC)),
            I("Factures", T.Entier, lignes.Count(l => !l.Avoir)), I("Avoirs TTC", T.Montant, -lignes.Where(l => l.Avoir).Sum(l => l.TTC)),
        ];
        if (regroupement == "piece")
            return (indicateurs, [new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 1), Col("numero", "Pièce", T.Texte, 1.6), Col("type", "Type", T.Texte, 0.9), Col("client", "Client", T.Texte, 2.4),
                Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("commercial", "Commercial", T.Texte, 1.5),
                Col("ht", "Montant HT", T.Montant, 1.5, true), Col("ttc", "Montant TTC", T.Montant, 1.5, true),
            ], lignes.Select(l => L(new Dictionary<string, object?>
            {
                ["date"] = l.Date, ["numero"] = l.Numero, ["type"] = l.Avoir ? "Avoir" : "Facture", ["client"] = Client(l), ["projet"] = ctx.CodeProjet(l.ProjetId, l.ProjetCode),
                ["entite"] = l.Entite, ["commercial"] = Commercial(l), ["ht"] = l.HT, ["ttc"] = l.TTC,
            }, LienProjet(l.ProjetId), l.Entite)).ToList(), "Aucune facture sur la période.")]);
        Func<LigneCA, string> cle = regroupement switch
        {
            "mois" => l => l.Date.ToString("yyyy-MM"),
            "client" => Client,
            "entite" => l => CatalogueEtats.LibelleEntite(l.Entite),
            _ => Commercial,
        };
        var titre = ctx.Def.Choix!.Options.FirstOrDefault(o => o.Key == regroupement).Value?.Replace("Par ", "") ?? "groupe";
        var totalHt = lignes.Sum(l => l.HT);
        var groupes = lignes.GroupBy(cle).Select(g => L(new Dictionary<string, object?>
        {
            ["groupe"] = regroupement == "mois" ? Mois(new DateOnly(int.Parse(g.Key[..4]), int.Parse(g.Key[5..]), 1)) : g.Key,
            ["cle"] = g.Key, ["pieces"] = g.Count(), ["ht"] = g.Sum(l => l.HT), ["ttc"] = g.Sum(l => l.TTC),
            ["part"] = totalHt == 0 ? null : Math.Round(g.Sum(l => l.HT) * 100 / totalHt, 1),
        })).OrderBy(l => regroupement == "mois" ? l.Valeurs["cle"] as string : null).ThenByDescending(l => regroupement == "mois" ? 0 : (decimal)l.Valeurs["ht"]!).ToList();
        return (indicateurs, [new SectionEtat(null,
        [
            Col("groupe", char.ToUpper(titre[0]) + titre[1..], T.Texte, 3), Col("pieces", "Pièces", T.Entier, 0.9, true), Col("ht", "Montant HT", T.Montant, 1.6, true),
            Col("ttc", "Montant TTC", T.Montant, 1.6, true), Col("part", "Part du HT", T.Pourcentage, 1),
        ], groupes, "Aucune facture sur la période.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Carnet(Ctx ctx, CancellationToken ct)
    {
        var tous = ctx.F.Choix == "tous";
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var commandes = await src.CommandesAsync(projets.Select(p => p.Id).ToList(), ct);
        var bons = (await src.BonsAsync(null, ct)).GroupBy(b => b.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        var factures = (await src.FacturesAsync(null, ct)).GroupBy(f => f.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        var lignes = projets.Where(p => commandes.ContainsKey(p.Id)).Select(p =>
        {
            var c = commandes[p.Id];
            var livre = (bons.GetValueOrDefault(p.Id) ?? []).Sum(b => b.MontantHT);
            var facture = (factures.GetValueOrDefault(p.Id) ?? []).Sum(f => f.NetHT - f.AvoirsHT);
            var resteLivrer = Math.Max(0, c.NetHT - livre); var resteFacturer = Math.Max(0, c.NetHT - facture);
            return (Reste: resteLivrer + resteFacturer, Ligne: L(new Dictionary<string, object?>
            {
                ["projet"] = p.Code, ["libelle"] = p.Libelle, ["client"] = ctx.Nom(p.ClientId), ["entite"] = p.Entite, ["statut"] = p.StatutLibelle,
                ["date"] = DateOnly.FromDateTime(c.PremiereValidation), ["commande"] = c.NetHT, ["livre"] = livre, ["resteLivrer"] = resteLivrer,
                ["facture"] = facture, ["resteFacturer"] = resteFacturer,
            }, LienProjet(p.Id), p.Entite));
        }).Where(x => tous || x.Reste > 0).Select(x => x.Ligne).ToList();
        var colonnes = new[]
        {
            Col("projet", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.3), Col("client", "Client", T.Texte, 2.2), Col("entite", "Société", T.Entite, 0.9),
            Col("statut", "Statut", T.Texte, 1.2), Col("date", "Commandé le", T.Date, 1), Col("commande", "Commandé HT", T.Montant, 1.5, true),
            Col("livre", "Livré HT", T.Montant, 1.5, true), Col("resteLivrer", "Reste à livrer", T.Montant, 1.5, true), Col("facture", "Facturé HT", T.Montant, 1.5, true),
            Col("resteFacturer", "Reste à facturer", T.Montant, 1.5, true),
        };
        decimal S(string cle) => lignes.Sum(l => Calculs.EnDecimal(l.Valeurs[cle]));
        return (
        [
            I("Projets commandés", T.Entier, lignes.Count), I("Commandé HT", T.Montant, S("commande")), I("Livré HT", T.Montant, S("livre")),
            I("Reste à livrer HT", T.Montant, S("resteLivrer")), I("Facturé HT", T.Montant, S("facture")), I("Reste à facturer HT", T.Montant, S("resteFacturer")),
        ], [new SectionEtat(null, colonnes, lignes, "Aucune commande en cours pour ces filtres.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Devis(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        // Date d'un devis pour la période : sa remise au client, sinon sa validation, sinon sa date (brouillon).
        static DateOnly DateDe(DevisSynthese d) => d.EnvoyeLe is { } e ? DateOnly.FromDateTime(e) : d.ValideLe is { } v ? DateOnly.FromDateTime(v) : d.DateDevis;
        var dansPeriode = (await src.DevisAsync(projets.Select(p => p.Id).ToList(), ct))
            .Where(d => d.Etat != "remplace" && DateDe(d) >= ctx.Du && DateDe(d) <= ctx.Au).ToList();
        var liste = dansPeriode.Where(d => (ctx.F.Choix ?? "en_cours") switch
        {
            "en_cours" => d.Etat is "brouillon" or "envoye" or "expire",
            "valide" => d.Etat == "valide",
            "annule" => d.Etat == "annule",
            _ => true,
        }).OrderByDescending(DateDe).ToList();
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        var enAttente = dansPeriode.Where(d => d.Etat is "envoye" or "expire").ToList();
        var valides = dansPeriode.Where(d => d.Etat == "valide").ToList();
        var parCommercial = new SectionEtat("Par commercial",
            [Col("commercial", "Commercial", T.Texte, 2.4), Col("remis", "Devis remis", T.Entier, 1, true), Col("valides", "Validés", T.Entier, 1, true),
             Col("montant", "Validé HT", T.Montant, 1.5, true), Col("taux", "Taux de transformation", T.Pourcentage, 1.2)],
            dansPeriode.GroupBy(d => d.CommercialNom ?? ctx.Projet(d.ProjetId)?.CommercialNom ?? "Sans commercial").Select(g => L(new Dictionary<string, object?>
            {
                ["commercial"] = g.Key, ["remis"] = g.Count(d => d.Etat is "envoye" or "expire" or "valide" or "annule"), ["valides"] = g.Count(d => d.Etat == "valide"),
                ["montant"] = g.Where(d => d.Etat == "valide").Sum(d => d.NetHT), ["taux"] = Calculs.TauxTransformation(g.Select(d => d.Etat)),
            })).OrderByDescending(l => (decimal)l.Valeurs["montant"]!).ToList());
        return (
        [
            I("Devis listés", T.Entier, liste.Count), I("Montant HT listé", T.Montant, liste.Sum(d => d.NetHT)),
            I("En attente du client", T.Entier, enAttente.Count), I("Montant en attente HT", T.Montant, enAttente.Sum(d => d.NetHT)),
            I("Validés HT", T.Montant, valides.Sum(d => d.NetHT)),
            I("Taux de transformation", T.Pourcentage, Calculs.TauxTransformation(dansPeriode.Select(d => d.Etat))),
        ], [SectionDevis(null, ctx, liste), parCommercial]);
    }

    // ---------------------------------------------------------------- Exécution

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> NonLivres(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var commandes = await src.CommandesAsync(projets.Select(p => p.Id).ToList(), ct);
        var bons = (await src.BonsAsync(null, ct)).GroupBy(b => b.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        var nonLivres = projets.Select(p => (P: p, N: Calculs.NonLivre(commandes.GetValueOrDefault(p.Id), bons.GetValueOrDefault(p.Id) ?? [])))
            .Where(x => x.N is not null).ToList();
        await Nommer(ctx, nonLivres.Select(x => x.P.ClientId), ct);
        var lignes = nonLivres.Select(x => L(new Dictionary<string, object?>
        {
            ["code"] = x.P.Code, ["libelle"] = x.P.Libelle, ["client"] = ctx.Nom(x.P.ClientId), ["entite"] = x.P.Entite,
            ["statut"] = x.P.StatutLibelle + (x.P.Bloque ? " (bloqué)" : ""), ["commandees"] = x.N!.DallesCommandees, ["livrees"] = x.N.DallesLivrees,
            ["restantes"] = x.N.DallesRestantes, ["commande"] = x.N.CommandeHT, ["livre"] = x.N.LivreHT, ["reste"] = x.N.ResteHT,
            ["avancement"] = Calculs.Avancement(x.P.Dalles),
        }, LienProjet(x.P.Id), x.P.Entite)).ToList();
        return (
        [
            I("Projets non livrés", T.Entier, lignes.Count), I("Dalles à livrer", T.Entier, nonLivres.Sum(x => x.N!.DallesRestantes)),
            I("Commandé HT", T.Montant, nonLivres.Sum(x => x.N!.CommandeHT)), I("Reste à livrer HT", T.Montant, nonLivres.Sum(x => x.N!.ResteHT)),
        ],
        [
            new SectionEtat(null, [
                Col("code", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.4), Col("client", "Client", T.Texte, 2.2), Col("entite", "Société", T.Entite, 0.9),
                Col("statut", "Statut", T.Texte, 1.2), Col("avancement", "Avancement", T.Pourcentage, 1), Col("commandees", "Dalles commandées", T.Entier, 1, true),
                Col("livrees", "Dalles livrées", T.Entier, 1, true), Col("restantes", "Dalles à livrer", T.Entier, 1, true),
                Col("commande", "Commandé HT", T.Montant, 1.5, true), Col("livre", "Livré HT", T.Montant, 1.5, true), Col("reste", "Reste à livrer HT", T.Montant, 1.5, true),
            ], lignes, "Tous les projets commandés sont livrés."),
        ]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Avancement(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet)
            .Where(p => string.IsNullOrEmpty(ctx.F.Choix) || p.Statut == ctx.F.Choix).ToList();
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        var lignes = projets.Select(p => L(new Dictionary<string, object?>
        {
            ["code"] = p.Code, ["libelle"] = p.Libelle, ["client"] = ctx.Nom(p.ClientId), ["entite"] = p.Entite,
            ["statut"] = p.StatutLibelle + (p.Bloque ? " (bloqué)" : ""), ["dalles"] = p.Dalles.Count, ["commencees"] = p.Dalles.Count(z => z.Commencee),
            ["terminees"] = p.Dalles.Count(z => z.Terminee), ["surface"] = p.Surface, ["surfaceTerminee"] = p.Dalles.Where(z => z.Terminee).Sum(z => z.Surface),
            ["avancement"] = Calculs.Avancement(p.Dalles),
        }, LienProjet(p.Id), p.Entite)).ToList();
        var dalles = projets.SelectMany(p => p.Dalles).ToList();
        var parEtape = dalles.GroupBy(z => (Rang: z.Terminee ? int.MaxValue : z.EtapesFaites, Etape: z.EtapeCourante ?? "Terminée"))
            .OrderBy(g => g.Key.Rang)
            .Select(g => L(new Dictionary<string, object?>
            {
                ["etape"] = g.Key.Rang == int.MaxValue ? "Terminée" : $"{g.Key.Rang + 1}. {g.Key.Etape}", ["dalles"] = g.Count(), ["surface"] = g.Sum(x => x.Surface),
            })).ToList();
        return (
        [
            I("Projets", T.Entier, projets.Count), I("Dalles", T.Entier, dalles.Count), I("Dalles commencées", T.Entier, dalles.Count(z => z.Commencee)),
            I("Dalles terminées", T.Entier, dalles.Count(z => z.Terminee)), I("Surface terminée", T.Surface, dalles.Where(z => z.Terminee).Sum(z => z.Surface)),
            I("Avancement global", T.Pourcentage, Calculs.Avancement(dalles)),
        ],
        [
            new SectionEtat("Projets", [
                Col("code", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.5), Col("client", "Client", T.Texte, 2.2), Col("entite", "Société", T.Entite, 0.9),
                Col("statut", "Statut", T.Texte, 1.3), Col("dalles", "Dalles", T.Entier, 0.8, true),
                Col("commencees", "Commencées", T.Entier, 1, true), Col("terminees", "Terminées", T.Entier, 1, true), Col("surface", "Surface (m²)", T.Surface, 1.2, true),
                Col("surfaceTerminee", "Surface terminée", T.Surface, 1.2, true), Col("avancement", "Avancement", T.Pourcentage, 1),
            ], lignes, "Aucun projet pour ces filtres."),
            new SectionEtat("Dalles par étape à faire", [Col("etape", "Étape à faire", T.Texte, 3),
                Col("dalles", "Dalles", T.Entier, 1, true), Col("surface", "Surface (m²)", T.Surface, 1.3, true)], parEtape, "Aucune dalle."),
        ]);
    }
}
