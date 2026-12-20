using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;
using T = Progix.Modules.Synthese.Domain.TypesColonne;

namespace Progix.Modules.Synthese.Application;

/// <summary>Refus de calcul d'un état (filtre requis absent, client inconnu...), message prêt à afficher.</summary>
public sealed class RefusEtat(string message) : Exception(message);

/// <summary>
/// Calcul des états de synthèse (décidés le 2026-12-17) à partir des contrats des autres modules. La société imposée à un compte limité
/// (<see cref="DroitsUtilisateur.FiltreEntite"/>) est appliquée par l'appelant avant le calcul : chaque source ne rend alors que cette société.
/// </summary>
public partial class Constructeur(Sources src)
{
    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    private static readonly IReadOnlyDictionary<string, string> Modes = new Dictionary<string, string>
    {
        ["virement"] = "Virement", ["cheque"] = "Chèque", ["especes"] = "Espèces", ["effet"] = "Effet", ["carte"] = "Carte", ["lcn"] = "LCN",
    };

    private static readonly IReadOnlyDictionary<string, string> EtatsDevis = new Dictionary<string, string>
    {
        ["brouillon"] = "Brouillon", ["envoye"] = "Envoyé", ["expire"] = "Expiré", ["valide"] = "Validé", ["annule"] = "Rejeté", ["remplace"] = "Remplacé",
    };

    private static readonly IReadOnlyDictionary<string, string> EtatsAchat = new Dictionary<string, string>
    {
        ["en_attente"] = "En attente", ["partielle"] = "Partiellement reçue", ["recue"] = "Reçue", ["annulee"] = "Annulée",
    };

    private static readonly IReadOnlyDictionary<string, string> EtatsVente = new Dictionary<string, string>
    {
        ["ouvert"] = "Ouverte", ["accepte"] = "Acceptée", ["refuse"] = "Refusée", ["emis"] = "Émise", ["annule"] = "Annulée",
    };

    private static string Mode(string m) => Modes.GetValueOrDefault(m, m);

    /// <summary>Contexte d'un calcul : filtres, projets des deux sociétés et libellés.</summary>
    private sealed class Ctx(FiltresEtat f, DefinitionEtat def, IReadOnlyDictionary<Guid, ProjetSynthese> projets, IReadOnlyDictionary<string, string> activites)
    {
        public FiltresEtat F { get; } = f;
        public DefinitionEtat Def { get; } = def;
        public IReadOnlyDictionary<Guid, ProjetSynthese> Projets { get; } = projets;
        public DateOnly Jour { get; } = Aujourdhui;
        public DateOnly Du => F.Du ?? new DateOnly(Jour.Year, 1, 1);
        public DateOnly Au => F.Au ?? Jour;
        public Dictionary<Guid, string> Noms { get; } = [];

        public ProjetSynthese? Projet(Guid? id) => id is { } x ? Projets.GetValueOrDefault(x) : null;

        public string ActiviteDe(string source, Guid? projetId) =>
            source == SourcesPieces.Negoce ? CatalogueEtats.VenteDirecte : Projet(projetId)?.Activite ?? "";

        public string LibelleActivite(string code) =>
            code == CatalogueEtats.VenteDirecte ? "Ventes directes" : activites.GetValueOrDefault(code) ?? (code == "post_tension" ? "Post-tension" : code);

        public string Nom(Guid id) => Noms.GetValueOrDefault(id) ?? "";

        public string CodeProjet(Guid? id, string source = SourcesPieces.Projets) => Projet(id)?.Code ?? (source == SourcesPieces.Negoce ? "Vente directe" : "");

        /// <summary>Filtres client, projet, activité et commercial appliqués à une pièce (la société est déjà filtrée par la source).</summary>
        public bool Retenu(Guid clientId, Guid? projetId, string source = SourcesPieces.Projets)
        {
            if (F.Client is { } c && clientId != c) return false;
            if (F.Projet is { } p && projetId != p) return false;
            if (!string.IsNullOrEmpty(F.Activite) && ActiviteDe(source, projetId) != F.Activite) return false;
            if (F.Commercial is { } co && Projet(projetId)?.CommercialId != co) return false;
            return true;
        }

        public bool RetenuProjet(ProjetSynthese p) =>
            (F.Client is not { } c || p.ClientId == c) && (F.Projet is not { } pr || p.Id == pr)
            && (string.IsNullOrEmpty(F.Activite) || p.Activite == F.Activite) && (F.Commercial is not { } co || p.CommercialId == co);
    }

    private static ColonneEtat Col(string cle, string titre, string type = T.Texte, double largeur = 1, bool total = false) => new(cle, titre, type, largeur, total);

    private static LigneEtat L(IDictionary<string, object?> v, string? lien = null, string? entite = null) => new(new Dictionary<string, object?>(v), lien, entite);

    private static string? LienProjet(Guid? id) => id is { } x ? $"/projets/{x}" : null;

    /// <summary>Calcule un état. <paramref name="f"/> porte déjà la société imposée au compte.</summary>
    public async Task<EtatSynthese> ConstruireAsync(DefinitionEtat def, FiltresEtat f, CancellationToken ct)
    {
        if (def.Requis == "client" && f.Client is null) throw new RefusEtat("Choisissez un client pour établir sa fiche de synthèse.");
        if (def.Requis == "projet" && f.Projet is null) throw new RefusEtat("Choisissez un projet pour établir sa fiche de synthèse.");
        if (f.Du is { } du && f.Au is { } au && du > au) throw new RefusEtat("La date de début doit précéder la date de fin.");
        if (f.LivDu is { } ld && f.LivAu is { } la && ld > la) throw new RefusEtat("La date de début de livraison doit précéder la date de fin.");
        // Seuls les critères de l'état sont pris en compte (Centre d'infos, 2026-12-20).
        f = f.Restreindre(def);
        var activites = (await src.ActivitesAsync(ct)).ToDictionary(a => a.Code, a => a.Libelle);
        var ctx = new Ctx(f, def, await src.ProjetsParIdAsync(ct), activites);
        var (indicateurs, sections) = def.Code switch
        {
            "fiche-client" => await FicheClient(ctx, ct),
            "fiche-projet" => await FicheProjet(ctx, ct),
            "clients" => await Clients(ctx, ct),
            "impayes" => await Impayes(ctx, ct),
            "balance-agee" => await Balance(ctx, ct),
            "depenses-tresorerie" => await Depenses(ctx, ct),
            "chiffre-affaires" => await ChiffreAffaires(ctx, ct),
            "devis" => await Devis(ctx, ct),
            "demandes-devis" => await DemandesDevis(ctx, ct),
            "reclamations" => await Reclamations(ctx, ct),
            "non-livres" => await NonLivres(ctx, ct),
            "avancement" => await Avancement(ctx, ct),
            "ventes-directes" => await VentesDirectes(ctx, ct),
            "achats" => await Achats(ctx, ct),
            "liste-projets" => await ListeProjets(ctx, ct),
            "liste-factures" => await ListeFactures(ctx, ct),
            "factures-reglements" => await FacturesReglements(ctx, ct),
            "factures-non-soldees" => await FacturesNonSoldees(ctx, ct),
            "liste-reglements" => await ListeReglements(ctx, ct),
            "liste-produits" => await ListeProduits(ctx, ct, "tous"),
            "produits-rupture" => await ListeProduits(ctx, ct, "rupture"),
            "produits-commandes" => await ProduitsCommandes(ctx, ct, nonSoldes: false),
            "produits-commandes-non-soldes" => await ProduitsCommandes(ctx, ct, nonSoldes: true),
            "produits-livres" => await ProduitsLivres(ctx, ct),
            "liste-bl" => await ListeBons(ctx, ct, "tous"),
            "bl-non-factures" => await ListeBons(ctx, ct, "non-factures"),
            "bl-factures-non-regles" => await BonsFacturesNonRegles(ctx, ct),
            "entrees-stock" => await MouvementsStock(ctx, ct, entrees: true),
            "sorties-hors-ventes" => await MouvementsStock(ctx, ct, entrees: false),
            "liste-devis" => await ListeDevis(ctx, ct),
            "detail-reglements-factures" => await DetailReglementsFactures(ctx, ct),
            "liste-avoirs" => await ListeAvoirs(ctx, ct),
            "commandes-non-soldees" => await CommandesNonSoldees(ctx, ct),
            "produits-factures" => await ProduitsFactures(ctx, ct),
            "produits-stock" => await ListeProduits(ctx, ct, "stock"),
            "releve-clients" => await Releve(ctx, ct),
            _ => throw new RefusEtat("État inconnu."),
        };
        sections = sections.Select((s, i) => i == 0 ? Grouper(Trier(s, f.Tri, f.Desc), f) : s).ToList();
        return new EtatSynthese(def.Code, Titre(def, ctx), def.Theme, f.Entite, await FiltresEnClair(def, ctx, ct), def.Paysage, indicateurs, sections, def.Statistique);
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
        // Une section à sous-totaux (relevé) garde son ordre : le tri casserait les groupes.
        if (string.IsNullOrEmpty(cle) || s.Colonnes.FirstOrDefault(c => c.Cle == cle) is not { } col || s.Lignes.Any(l => !l.Ordinaire)) return s;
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

    /// <summary>
    /// Rappel des critères pris en compte, comme sous le titre des états de l'ancien logiciel : un critère par ligne, même vide (« Client : »),
    /// les cases cochées seulement quand elles le sont.
    /// </summary>
    private async Task<IReadOnlyList<string>> FiltresEnClair(DefinitionEtat def, Ctx ctx, CancellationToken ct)
    {
        var f = ctx.F;
        var r = new List<string>();
        static string Dt(DateOnly? d) => d?.ToString("dd/MM/yyyy") ?? "";
        var liste = def.Theme == CatalogueEtats.PartieListe;
        if (def.Prend(Criteres.Entite)) r.Add($"Société : {(f.Entite is null ? "les deux sociétés" : CatalogueEtats.LibelleEntite(f.Entite))}");
        if (def.Prend(Criteres.Client) && def.Code != "fiche-client")
        {
            if (f.Client is { } c) await Nommer(ctx, [c], ct);
            r.Add($"Client : {(f.Client is { } x ? ctx.Nom(x) : "")}");
        }
        if (def.Prend(Criteres.Periode))
            r.Add(liste ? $"Date du : {Dt(f.Du)}   Au : {Dt(f.Au)}" : $"Date du : {ctx.Du:dd/MM/yyyy}   Au : {ctx.Au:dd/MM/yyyy}");
        if (def.Prend(Criteres.Livraison)) r.Add($"Livraison du : {Dt(f.LivDu)}   Au : {Dt(f.LivAu)}");
        if (def.Prend(Criteres.Projet) && def.Code != "fiche-projet")
            r.Add($"Projet attaché : {(ctx.Projet(f.Projet) is { } p ? $"{p.Code} {p.Libelle}" : "")}");
        if (def.Prend(Criteres.Commercial))
            r.Add($"Commercial(e) : {(f.Commercial is { } co ? ctx.Projets.Values.FirstOrDefault(x => x.CommercialId == co)?.CommercialNom ?? "inconnu" : "")}");
        if (def.Prend(Criteres.Activite)) r.Add($"Activité : {(string.IsNullOrEmpty(f.Activite) ? "" : ctx.LibelleActivite(f.Activite))}");
        if (def.Prend(Criteres.Mode)) r.Add($"Mode de règlement : {(f.Mode is null ? "" : Mode(f.Mode))}");
        if (def.Prend(Criteres.EtatReglement)) r.Add($"État du règlement : {(f.EtatReglement is null ? "" : CalculsListes.EtatsReglement.GetValueOrDefault(f.EtatReglement, f.EtatReglement))}");
        if (def.Prend(Criteres.Famille)) r.Add($"Famille produit : {f.Famille}");
        if (def.Prend(Criteres.Produit)) r.Add($"Nom du produit : {f.Produit}");
        if (def.Prend(Criteres.Mesure)) r.Add($"Mesure : {f.Mesure}");
        if (def.Prend(Criteres.Solde)) r.Add($"Montant solde >= : {(f.Solde is { } so ? Exports.Texte(so, T.Montant) : "")}");
        if (def.Prend(Criteres.DevisConfirme)) r.Add($"Devis confirmé : {(f.Confirme is null ? "Tout" : f.Confirme.Value ? "Oui" : "Non")}");
        if (def.Prend(Criteres.Facture)) r.Add($"Facture n° : {f.Facture}");
        if (def.Prend(Criteres.Tva) && f.Tva is { } tva) r.Add($"Taux TVA : {Exports.Texte(tva, T.Nombre)} %");
        if (def.Choix is { } choix && (f.Choix ?? choix.Defaut) is { Length: > 0 } valeur && choix.Options.FirstOrDefault(o => o.Key == valeur) is { Key: not null } o)
            r.Add($"{choix.Libelle} : {o.Value}");
        var cases = new[]
        {
            (f.Detail, "Avec détail"), (f.TriLivraison, "Avec tri sur date livraison"), (f.Groupage, "Groupage par client"),
            (f.GroupeProduit, "Liste groupée par produit"), (f.AvecSurface, "Liste avec total surface"),
        }.Where(x => x.Item1).Select(x => x.Item2).ToList();
        if (cases.Count > 0) r.Add(string.Join(" · ", cases));
        return r;
    }

    /// <summary>Lien vers la fiche de synthèse d'un client, dans le Centre d'infos.</summary>
    private static string LienFiche(Guid client) => $"/synthese?etat=fiche-client&client={client}&vue=apercu";

    /// <summary>
    /// Groupages du premier tableau, après le tri : liste groupée par produit (une ligne par produit, ou par client et produit), puis sous-totaux par client.
    /// </summary>
    public static SectionEtat Grouper(SectionEtat s, FiltresEtat f)
    {
        if (f.GroupeProduit && s.Colonnes.Any(c => c.Cle == "produit"))
            s = Groupage.Regrouper(s, f.Groupage && s.Colonnes.Any(c => c.Cle == "client") ? ["client", "produit"] : ["produit"]);
        if (f.Groupage) s = Groupage.SousTotaux(s, "client");
        return s;
    }

    private async Task Nommer(Ctx ctx, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var manquants = ids.Where(i => i != Guid.Empty && !ctx.Noms.ContainsKey(i)).Distinct().ToList();
        if (manquants.Count == 0) return;
        foreach (var (k, v) in await src.NomsAsync(manquants, ct)) ctx.Noms[k] = v;
    }

    private static IndicateurEtat I(string libelle, string type, decimal? valeur, bool alerte = false) => new(libelle, type, valeur, alerte);

    // ---------------------------------------------------------------- Clients et projets

    private static readonly ColonneEtat[] ColonnesProjets =
    [
        Col("code", "Projet", T.Texte, 1.7), Col("libelle", "Libellé", T.Texte, 2.6), Col("client", "Client", T.Texte, 2.4), Col("entite", "Société", T.Entite, 0.9),
        Col("activite", "Activité", T.Texte, 1.5), Col("statut", "Statut", T.Texte, 1.3), Col("surface", "Surface (m²)", T.Surface, 1.3, true),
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
        ["code"] = p.Code, ["libelle"] = p.Libelle, ["client"] = ctx.Nom(p.ClientId), ["entite"] = p.Entite, ["activite"] = p.ActiviteLibelle,
        ["statut"] = p.StatutLibelle + (p.Bloque ? " (bloqué)" : ""), ["surface"] = p.Surface, ["commande"] = s?.CommandeTTC ?? 0, ["facture"] = s?.FactureTTC ?? 0,
        ["encaisse"] = s?.EncaisseTTC ?? 0, ["reste"] = s?.ResteDu ?? 0,
    }, LienProjet(p.Id), p.Entite);

    private static IReadOnlyList<IndicateurEtat> IndicateursProjets(List<(ProjetSynthese P, SituationProjet? S)> l) =>
    [
        I("Projets", T.Entier, l.Count), I("Surface", T.Surface, l.Sum(x => x.P.Surface)), I("Devis validés TTC", T.Montant, l.Sum(x => x.S?.CommandeTTC ?? 0)),
        I("Facturé TTC", T.Montant, l.Sum(x => x.S?.FactureTTC ?? 0)), I("Encaissé", T.Montant, l.Sum(x => x.S?.EncaisseTTC ?? 0)),
        I("Reste dû", T.Montant, l.Sum(x => x.S?.ResteDu ?? 0), l.Sum(x => x.S?.ResteDu ?? 0) > 0),
    ];

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Clients(Ctx ctx, CancellationToken ct)
    {
        var l = await ProjetsFiltres(ctx, ct);
        var ouvertes = (await src.PiecesOuvertesAsync(ctx.F.Entite, ct)).Where(p => ctx.Retenu(p.ClientId, p.ProjetId, p.Source)).ToList();
        var retours = (await src.RetoursAsync(ctx.F.Entite, ct)).Where(r => !r.Regularise && ctx.Retenu(r.ClientId, r.ProjetId, r.Source)).ToList();
        var clients = l.Select(x => x.P.ClientId).Concat(ouvertes.Select(o => o.ClientId)).Concat(retours.Select(r => r.ClientId)).Distinct().ToList();
        await Nommer(ctx, clients, ct);
        var colonnes = new[]
        {
            Col("client", "Client", T.Texte, 3), Col("projets", "Projets", T.Entier, 0.8, true), Col("commande", "Devis validés TTC", T.Montant, 1.6, true),
            Col("facture", "Facturé TTC", T.Montant, 1.6, true), Col("encaisse", "Encaissé", T.Montant, 1.6, true), Col("reste", "Reste dû", T.Montant, 1.6, true),
            Col("nonReglees", "Factures non réglées", T.Montant, 1.6, true), Col("echu", "Dont échu", T.Montant, 1.5, true),
            Col("bl", "Livré non facturé", T.Montant, 1.5, true), Col("impayes", "Impayés", T.Montant, 1.4, true),
        };
        var lignes = clients.Select(c =>
        {
            var siens = l.Where(x => x.P.ClientId == c).ToList();
            var factures = Calculs.NonReglees(ouvertes.Where(o => o.ClientId == c), ctx.Jour);
            return L(new Dictionary<string, object?>
            {
                ["client"] = ctx.Nom(c), ["projets"] = siens.Count, ["commande"] = siens.Sum(x => x.S?.CommandeTTC ?? 0), ["facture"] = siens.Sum(x => x.S?.FactureTTC ?? 0),
                ["encaisse"] = siens.Sum(x => x.S?.EncaisseTTC ?? 0), ["reste"] = siens.Sum(x => x.S?.ResteDu ?? 0), ["nonReglees"] = factures.Sum(x => x.ResteTTC),
                ["echu"] = factures.Where(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0).Sum(x => x.ResteTTC),
                ["bl"] = Calculs.LivresNonFactures(ouvertes.Where(o => o.ClientId == c)).Sum(x => x.ResteTTC), ["impayes"] = retours.Where(r => r.ClientId == c).Sum(r => r.Montant),
            }, LienFiche(c));
        }).OrderBy(x => x.Valeurs["client"] as string).ToList();
        return (
        [
            I("Clients", T.Entier, lignes.Count), I("Reste dû", T.Montant, lignes.Sum(x => Calculs.EnDecimal(x.Valeurs["reste"]))),
            I("Factures non réglées", T.Montant, lignes.Sum(x => Calculs.EnDecimal(x.Valeurs["nonReglees"]))),
            I("Dont échu", T.Montant, lignes.Sum(x => Calculs.EnDecimal(x.Valeurs["echu"])), true),
            I("Impayés non régularisés", T.Montant, retours.Sum(r => r.Montant), retours.Count > 0),
        ], [new SectionEtat(null, colonnes, lignes, "Aucun client pour ces filtres.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> FicheClient(Ctx ctx, CancellationToken ct)
    {
        var id = ctx.F.Client!.Value;
        if (await src.ClientAsync(id, ct) is null) throw new RefusEtat("Client introuvable.");
        await Nommer(ctx, [id], ct);
        var l = await ProjetsFiltres(ctx, ct);
        var ouvertes = (await src.PiecesOuvertesAsync(ctx.F.Entite, ct)).Where(p => p.ClientId == id).ToList();
        var factures = Calculs.NonReglees(ouvertes, ctx.Jour);
        var bons = Calculs.LivresNonFactures(ouvertes);
        var reglements = (await src.ReglementsAsync(new DateOnly(2000, 1, 1), ctx.Jour, ctx.F.Entite, ct)).Where(r => r.ClientId == id).OrderByDescending(r => r.Date).ToList();
        var retours = (await src.RetoursAsync(ctx.F.Entite, ct)).Where(r => r.ClientId == id).ToList();
        var devis = (await src.DevisProjetsAsync(l.Select(x => x.P.Id).ToList(), ct)).Where(d => d.Etat != "remplace").OrderByDescending(d => d.EnvoyeLe ?? d.ValideLe).ToList();
        var reclamations = (await src.ReclamationsAsync(null, null, ctx.F.Entite, ct)).Where(r => r.PartenaireId == id).ToList();
        var demandes = (await src.DemandesDevisAsync(null, null, ctx.F.Entite, ct)).Where(d => d.PartenaireId == id).ToList();

        var indicateurs = IndicateursProjets(l).Concat(
        [
            I("Factures non réglées", T.Montant, factures.Sum(x => x.ResteTTC)),
            I("Dont échu", T.Montant, factures.Where(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0).Sum(x => x.ResteTTC), factures.Any(x => Calculs.Retard(x.Echeance, ctx.Jour) > 0)),
            I("Livré non facturé TTC", T.Montant, bons.Sum(x => x.ResteTTC)),
            I("Impayés non régularisés", T.Montant, retours.Where(r => !r.Regularise).Sum(r => r.Montant), retours.Any(r => !r.Regularise)),
            I("Dernier règlement", T.Date, null),
        ]).ToList();
        if (reglements.FirstOrDefault() is { } dernier) indicateurs[^1] = new IndicateurEtat($"Dernier règlement le {dernier.Date:dd/MM/yyyy}", T.Montant, dernier.Montant);
        else indicateurs.RemoveAt(indicateurs.Count - 1);

        var colonnesProjets = ColonnesProjets.Where(c => c.Cle != "client").ToArray();
        return (indicateurs,
        [
            new SectionEtat("Projets", colonnesProjets, l.Select(x => LigneProjet(ctx, x.P, x.S)).ToList(), "Aucun projet."),
            SectionFactures("Factures non réglées", ctx, factures, avecClient: false),
            SectionBons("Livré non facturé", ctx, bons, avecClient: false),
            SectionReglements("Règlements reçus", ctx, reglements, avecClient: false),
            SectionRetours("Chèques et effets retournés", ctx, retours, await src.SuivisImpayesAsync(retours.Select(r => r.EncaissementId).ToList(), ct), avecClient: false),
            SectionDevis("Devis", ctx, devis, avecClient: false),
            SectionReclamations("Réclamations", ctx, reclamations, avecClient: false),
            SectionDemandes("Demandes de devis", ctx, demandes),
        ]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> FicheProjet(Ctx ctx, CancellationToken ct)
    {
        var p = ctx.Projet(ctx.F.Projet) ?? throw new RefusEtat("Projet introuvable.");
        if (ctx.F.Entite is { } e && p.Entite != e) throw new RefusEtat(RefusEntite.MessageProjet(p.Entite, e));
        await Nommer(ctx, [p.ClientId], ct);
        var s = (await src.SituationsAsync([p.Id], ct)).GetValueOrDefault(p.Id);
        var ouvertes = (await src.PiecesOuvertesAsync(p.Entite, ct)).Where(x => x.ProjetId == p.Id).ToList();
        var reglements = (await src.ReglementsAsync(new DateOnly(2000, 1, 1), ctx.Jour, p.Entite, ct)).Where(r => r.ProjetId == p.Id).OrderByDescending(r => r.Date).ToList();
        var retours = (await src.RetoursAsync(p.Entite, ct)).Where(r => r.ProjetId == p.Id).ToList();
        var devis = (await src.DevisProjetsAsync([p.Id], ct)).OrderByDescending(d => d.Numero).ThenByDescending(d => d.Version).ToList();
        var reclamations = (await src.ReclamationsAsync(null, null, p.Entite, ct)).Where(r => r.ProjetId == p.Id).ToList();
        var commande = (await src.CommandesAsync([p.Id], ct)).GetValueOrDefault(p.Id);
        var livraisons = (await src.LivraisonsAsync([p.Id], ct)).GetValueOrDefault(p.Id);

        var infos = new SectionEtat("Informations", [Col("rubrique", "Rubrique", T.Texte, 1), Col("valeur", "Valeur", T.Texte, 3)],
        new (string, string?)[]
        {
            ("Projet", $"{p.Code} · {p.Libelle}"), ("Client", ctx.Nom(p.ClientId)), ("Société", CatalogueEtats.LibelleEntite(p.Entite)), ("Activité", p.ActiviteLibelle),
            ("Type de construction", p.TypeLabel), ("Ville", p.Ville), ("Commercial", p.CommercialNom), ("Statut", p.StatutLibelle + (p.Bloque ? " (bloqué)" : "")),
            ("Créé le", p.DateCreation.ToString("dd/MM/yyyy")),
            ("Commandé HT", commande is null ? null : $"{commande.NetHT:N2} DH"), ("Livré HT", livraisons is null ? null : $"{livraisons.LivreHT:N2} DH"),
            ("Facturé HT", livraisons is null ? null : $"{livraisons.FactureHT:N2} DH"),
        }.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => L(new Dictionary<string, object?> { ["rubrique"] = x.Item1, ["valeur"] = x.Item2 })).ToList());

        var zones = new SectionEtat("Zones et avancement",
        [
            Col("reference", "Zone", T.Texte, 1.6), Col("emplacement", "Emplacement", T.Texte, 2.4), Col("surface", "Surface (m²)", T.Surface, 1.1, true),
            Col("etapes", "Étapes faites", T.Texte, 1), Col("avancement", "Avancement", T.Pourcentage, 1), Col("courante", "Étape à faire", T.Texte, 2.2),
            Col("livree", "Livrée", T.Texte, 0.8),
        ], p.Zones.Select(z => L(new Dictionary<string, object?>
        {
            ["reference"] = z.Reference, ["emplacement"] = z.Emplacement, ["surface"] = z.Surface, ["etapes"] = $"{z.EtapesFaites} / {z.EtapesTotal}",
            ["avancement"] = Calculs.Avancement([z]), ["courante"] = z.EtapeCourante ?? "Terminée",
            ["livree"] = livraisons?.DallesLivrees.Contains(z.Id) == true ? "Oui" : "",
        })).ToList(), "Aucune zone.");

        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            I("Surface", T.Surface, p.Surface), I("Zones terminées", T.Entier, p.Zones.Count(z => z.Terminee)), I("Avancement", T.Pourcentage, Calculs.Avancement(p.Zones)),
            I("Devis validés TTC", T.Montant, s?.CommandeTTC ?? 0), I("Facturé TTC", T.Montant, s?.FactureTTC ?? 0), I("Encaissé", T.Montant, s?.EncaisseTTC ?? 0),
            I("Reste dû", T.Montant, s?.ResteDu ?? 0, (s?.ResteDu ?? 0) > 0), I("Reste à facturer", T.Montant, s?.ResteAFacturer ?? 0),
            I("Effets en attente", T.Montant, s?.EffetsEnAttente ?? 0), I("Dépenses", T.Montant, s?.Depenses ?? 0),
        ];
        return (indicateurs,
        [
            infos, zones,
            SectionDevis("Devis", ctx, devis, avecClient: false),
            SectionFactures("Factures non réglées", ctx, Calculs.NonReglees(ouvertes, ctx.Jour), avecClient: false),
            SectionBons("Livré non facturé", ctx, Calculs.LivresNonFactures(ouvertes), avecClient: false),
            SectionReglements("Règlements reçus", ctx, reglements, avecClient: false),
            SectionRetours("Chèques et effets retournés", ctx, retours, await src.SuivisImpayesAsync(retours.Select(r => r.EncaissementId).ToList(), ct), avecClient: false),
            SectionReclamations("Réclamations", ctx, reclamations, avecClient: false),
        ]);
    }

    // ---------------------------------------------------------------- Sections communes

    private static SectionEtat SectionFactures(string? titre, Ctx ctx, IEnumerable<PieceOuverte> factures, bool avecClient = true) => new(titre,
    [
        Col("numero", "Facture", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("echeance", "Échéance", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("retard", "Retard", T.Jours, 0.9),
        Col("effets", "Dont effets", T.Montant, 1.4, true), Col("reste", "Reste TTC", T.Montant, 1.5, true),
    ], factures.Select(p => L(new Dictionary<string, object?>
    {
        ["numero"] = p.Numero, ["date"] = p.Date, ["echeance"] = p.Echeance, ["client"] = ctx.Nom(p.ClientId), ["projet"] = ctx.CodeProjet(p.ProjetId, p.Source),
        ["entite"] = p.Entite, ["retard"] = Calculs.Retard(p.Echeance, ctx.Jour), ["effets"] = p.EffetsEnPortefeuille, ["reste"] = p.ResteTTC,
    }, LienProjet(p.ProjetId), p.Entite)).ToList(), "Aucune facture non réglée.");

    private static SectionEtat SectionBons(string? titre, Ctx ctx, IEnumerable<PieceOuverte> bons, bool avecClient = true) => new(titre,
    [
        Col("numero", "Bon", T.Texte, 1.6), Col("date", "Livré le", T.Date, 1), Col("age", "Âge", T.Jours, 0.8),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("activite", "Activité", T.Texte, 1.4),
        Col("montant", "Valeur TTC", T.Montant, 1.5, true),
    ], bons.Select(p => L(new Dictionary<string, object?>
    {
        ["numero"] = p.Numero, ["date"] = p.Date, ["age"] = Calculs.Age(p.Date, ctx.Jour), ["client"] = ctx.Nom(p.ClientId), ["projet"] = ctx.CodeProjet(p.ProjetId, p.Source),
        ["entite"] = p.Entite, ["activite"] = ctx.LibelleActivite(ctx.ActiviteDe(p.Source, p.ProjetId)), ["montant"] = p.ResteTTC,
    }, LienProjet(p.ProjetId), p.Entite)).ToList(), "Aucun bon livré non facturé.");

    private static SectionEtat SectionReglements(string? titre, Ctx ctx, IEnumerable<ReglementClient> reglements, bool avecClient = true) => new(titre,
    [
        Col("date", "Date", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.6)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.6), Col("entite", "Société", T.Entite, 0.9), Col("activite", "Activité", T.Texte, 1.4), Col("mode", "Mode", T.Texte, 1),
        Col("echeance", "Échéance de l'effet", T.Date, 1.2), Col("montant", "Montant", T.Montant, 1.5, true),
    ], reglements.Select(r => L(new Dictionary<string, object?>
    {
        ["date"] = r.Date, ["client"] = ctx.Nom(r.ClientId), ["projet"] = ctx.CodeProjet(r.ProjetId, r.Source), ["entite"] = r.Entite,
        ["activite"] = ctx.LibelleActivite(ctx.ActiviteDe(r.Source, r.ProjetId)), ["mode"] = Mode(r.Mode), ["echeance"] = r.Echeance, ["montant"] = r.Montant,
    }, LienProjet(r.ProjetId), r.Entite)).ToList(), "Aucun règlement.");

    private static SectionEtat SectionRetours(string? titre, Ctx ctx, IEnumerable<RetourImpaye> retours, IReadOnlyDictionary<Guid, SuiviImpayeSynthese> suivis, bool avecClient = true) => new(titre,
    [
        Col("retourneLe", "Retourné le", T.Date, 1), Col("date", "Reçu le", T.Date, 1),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.4)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("mode", "Mode", T.Texte, 0.9), Col("reference", "Numéro", T.Texte, 1.2),
        Col("motif", "Motif", T.Texte, 2), Col("regularise", "Régularisé", T.Texte, 0.9), Col("relances", "Relances", T.Entier, 0.8, true),
        Col("dernierSuivi", "Dernier suivi", T.Date, 1), Col("montant", "Montant", T.Montant, 1.4, true),
    ], retours.Select(r => L(new Dictionary<string, object?>
    {
        ["retourneLe"] = r.RetourneLe, ["date"] = r.DateReglement, ["client"] = ctx.Nom(r.ClientId), ["projet"] = ctx.CodeProjet(r.ProjetId, r.Source), ["entite"] = r.Entite,
        ["mode"] = Mode(r.Mode), ["reference"] = r.Reference, ["motif"] = r.Motif, ["regularise"] = r.Regularise ? "Oui" : "Non",
        ["relances"] = suivis.GetValueOrDefault(r.EncaissementId)?.Nombre ?? 0,
        ["dernierSuivi"] = suivis.GetValueOrDefault(r.EncaissementId)?.Dernier is { } d ? DateOnly.FromDateTime(d) : null, ["montant"] = r.Montant,
    }, LienProjet(r.ProjetId), r.Entite)).ToList(), "Aucun chèque ni effet retourné.");

    private static SectionEtat SectionDevis(string? titre, Ctx ctx, IEnumerable<PieceAffaire> devis, bool avecClient = true) => new(titre,
    [
        Col("numero", "Devis", T.Texte, 1.8),
        .. avecClient ? [Col("client", "Client", T.Texte, 2.2)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("activite", "Activité", T.Texte, 1.3), Col("commercial", "Commercial", T.Texte, 1.4),
        Col("etat", "État", T.Texte, 1), Col("envoye", "Remis le", T.Date, 1), Col("valide", "Validé le", T.Date, 1),
        Col("ht", "Montant HT", T.Montant, 1.4, true), Col("ttc", "Montant TTC", T.Montant, 1.4, true),
    ], devis.Select(d =>
    {
        var p = ctx.Projet(d.CibleId);
        return L(new Dictionary<string, object?>
        {
            ["numero"] = d.Version > 1 ? $"{d.Numero} v{d.Version}" : d.Numero, ["client"] = ctx.Nom(d.ClientId), ["projet"] = p?.Code, ["entite"] = d.Entite,
            ["activite"] = p?.ActiviteLibelle, ["commercial"] = p?.CommercialNom, ["etat"] = EtatsDevis.GetValueOrDefault(d.Etat, d.Etat),
            ["envoye"] = d.EnvoyeLe is { } e ? DateOnly.FromDateTime(e) : null, ["valide"] = d.ValideLe is { } v ? DateOnly.FromDateTime(v) : null,
            ["ht"] = d.MontantHT, ["ttc"] = d.MontantTTC,
        }, LienProjet(d.CibleId), d.Entite);
    }).ToList(), "Aucun devis.");

    private static SectionEtat SectionReclamations(string? titre, Ctx ctx, IEnumerable<ReclamationSynthese> reclamations, bool avecClient = true) => new(titre,
    [
        Col("numero", "Réclamation", T.Texte, 1.4), Col("date", "Reçue le", T.Date, 1),
        .. avecClient ? [Col("tiers", "Client", T.Texte, 2.2)] : Array.Empty<ColonneEtat>(),
        Col("projet", "Projet", T.Texte, 1.4), Col("entite", "Société", T.Entite, 0.9), Col("description", "Objet", T.Texte, 3), Col("etape", "Étape", T.Texte, 1.1),
        Col("responsable", "Responsable", T.Texte, 1.5), Col("echeance", "Échéance", T.Date, 1), Col("relances", "Relances", T.Entier, 0.8, true),
        Col("cloturee", "Clôturée le", T.Date, 1),
    ], reclamations.Select(r => L(new Dictionary<string, object?>
    {
        ["numero"] = r.Numero, ["date"] = r.DateReception, ["tiers"] = r.Tiers, ["projet"] = ctx.Projet(r.ProjetId)?.Code ?? r.Projet, ["entite"] = r.Entite,
        ["description"] = r.Description.Length > 120 ? r.Description[..117] + "..." : r.Description, ["etape"] = r.EtapeLibelle, ["responsable"] = r.ResponsableNom,
        ["echeance"] = r.Echeance is { } e ? DateOnly.FromDateTime(e) : null, ["relances"] = r.Relances,
        ["cloturee"] = r.ClotureeLe is { } c ? DateOnly.FromDateTime(c) : null,
    }, $"/commercial/reclamations/{r.Id}", r.Entite)).ToList(), "Aucune réclamation.");

    private static SectionEtat SectionDemandes(string? titre, Ctx ctx, IEnumerable<DemandeDevisSynthese> demandes) => new(titre,
    [
        Col("code", "Demande", T.Texte, 1.4), Col("date", "Créée le", T.Date, 1), Col("libelle", "Libellé", T.Texte, 2.4), Col("tiers", "Client ou prospect", T.Texte, 2.2),
        Col("commercial", "Commercial", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("surface", "Surface (m²)", T.Surface, 1.1, true),
        Col("estimation", "Estimation HT", T.Montant, 1.4, true), Col("statut", "Statut", T.Texte, 1), Col("decideLe", "Décidée le", T.Date, 1),
        Col("delai", "Délai", T.Jours, 0.8), Col("projet", "Projet", T.Texte, 1.5),
    ], demandes.Select(d => L(new Dictionary<string, object?>
    {
        ["code"] = d.Code, ["date"] = DateOnly.FromDateTime(d.CreeLe), ["libelle"] = d.Libelle, ["tiers"] = d.Tiers, ["commercial"] = d.CommercialNom, ["entite"] = d.Entite,
        ["surface"] = d.Surface, ["estimation"] = d.EstimationHT, ["statut"] = d.StatutLibelle + (d.EnRetard ? " (en retard)" : ""),
        ["decideLe"] = d.DecideLe is { } x ? DateOnly.FromDateTime(x) : null, ["delai"] = d.DelaiJours, ["projet"] = d.ProjetCode,
    }, d.ProjetId is { } p ? $"/projets/{p}" : "/demandes-devis", d.Entite)).ToList(), "Aucune demande de devis.");

    // ---------------------------------------------------------------- Facturation et règlements

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Impayes(Ctx ctx, CancellationToken ct)
    {
        var retours = (await src.RetoursAsync(ctx.F.Entite, ct))
            .Where(r => ctx.Retenu(r.ClientId, r.ProjetId, r.Source) && r.RetourneLe >= ctx.Du && r.RetourneLe <= ctx.Au)
            .Where(r => ctx.F.Choix switch { "regularises" => r.Regularise, "non_regularises" => !r.Regularise, _ => true })
            .OrderByDescending(r => r.RetourneLe).ToList();
        await Nommer(ctx, retours.Select(r => r.ClientId), ct);
        var suivis = await src.SuivisImpayesAsync(retours.Select(r => r.EncaissementId).ToList(), ct);
        var ouverts = retours.Where(r => !r.Regularise).ToList();
        return (
        [
            I("Retours", T.Entier, retours.Count), I("Montant retourné", T.Montant, retours.Sum(r => r.Montant)),
            I("Non régularisés", T.Entier, ouverts.Count, ouverts.Count > 0), I("Montant non régularisé", T.Montant, ouverts.Sum(r => r.Montant), ouverts.Count > 0),
            I("Relances notées", T.Entier, suivis.Values.Sum(s => s.Nombre)),
        ], [SectionRetours(null, ctx, retours, suivis)]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Balance(Ctx ctx, CancellationToken ct)
    {
        var pieces = (await src.PiecesOuvertesAsync(ctx.F.Entite, ct)).Where(p => p.ResteTTC > 0 && ctx.Retenu(p.ClientId, p.ProjetId, p.Source)).ToList();
        await Nommer(ctx, pieces.Select(p => p.ClientId), ct);
        var colonnes = new List<ColonneEtat> { Col("client", "Client", T.Texte, 2.8), Col("entite", "Société", T.Entite, 0.9) };
        colonnes.AddRange(Calculs.Tranches.Select(t => Col(t.Cle, t.Libelle, T.Montant, 1.3, true)));
        colonnes.AddRange([Col("echu", "Échu", T.Montant, 1.3, true), Col("bl", "BL non facturés", T.Montant, 1.3, true), Col("total", "Total", T.Montant, 1.4, true)]);
        var lignes = pieces.GroupBy(p => (p.ClientId, p.Entite)).Select(g =>
        {
            var v = new Dictionary<string, object?> { ["client"] = ctx.Nom(g.Key.ClientId), ["entite"] = g.Key.Entite };
            var factures = g.Where(p => p.Type == TypesPiece.Facture).ToList();
            foreach (var t in Calculs.Tranches) v[t.Cle] = 0m;
            foreach (var p in factures) { var cle = Calculs.Tranches[Calculs.Tranche(Calculs.Age(p.Date, ctx.Jour))].Cle; v[cle] = (decimal)v[cle]! + p.ResteTTC; }
            v["echu"] = factures.Where(p => Calculs.Retard(p.Echeance, ctx.Jour) > 0).Sum(p => p.ResteTTC);
            v["bl"] = g.Where(p => p.Type == TypesPiece.BonNonFacture).Sum(p => p.ResteTTC);
            v["total"] = g.Sum(p => p.ResteTTC);
            return L(v, LienFiche(g.Key.ClientId), g.Key.Entite);
        }).OrderByDescending(l => (decimal)l.Valeurs["total"]!).ToList();
        var factures = pieces.Where(p => p.Type == TypesPiece.Facture).ToList();
        return (
        [
            I("Clients", T.Entier, lignes.Count), I("Total dû", T.Montant, pieces.Sum(p => p.ResteTTC)),
            I("Échu", T.Montant, factures.Where(p => Calculs.Retard(p.Echeance, ctx.Jour) > 0).Sum(p => p.ResteTTC), true),
            I("Plus de 60 jours", T.Montant, factures.Where(p => Calculs.Age(p.Date, ctx.Jour) >= 60).Sum(p => p.ResteTTC), true),
            I("BL non facturés", T.Montant, pieces.Where(p => p.Type == TypesPiece.BonNonFacture).Sum(p => p.ResteTTC)),
        ], [new SectionEtat(null, colonnes, lignes, "Aucune créance.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Depenses(Ctx ctx, CancellationToken ct)
    {
        var depenses = (await src.DepensesAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(d => ctx.F.Projet is not { } p || d.ProjetId == p).ToList();
        var encaisse = (await src.ReglementsAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(r => ctx.F.Projet is not { } p || r.ProjetId == p).Sum(r => r.Montant);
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
        var total = depenses.Sum(d => d.Montant);
        return (
        [
            I("Encaissé (règlements des clients)", T.Montant, encaisse), I("Dépenses", T.Montant, total), I("Solde", T.Montant, encaisse - total, encaisse - total < 0),
            I("Dépenses générales", T.Montant, depenses.Where(d => d.ProjetId is null).Sum(d => d.Montant)),
            I("Dépenses des projets", T.Montant, depenses.Where(d => d.ProjetId is not null).Sum(d => d.Montant)),
        ], [new SectionEtat("Dépenses", colonnes, lignes, "Aucune dépense sur la période."), parCategorie, parProjet]);
    }

    // ---------------------------------------------------------------- Commercial

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> ChiffreAffaires(Ctx ctx, CancellationToken ct)
    {
        var lignes = (await src.ChiffreAffairesAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct))
            .Where(l => ctx.Retenu(l.ClientId, l.ProjetId, l.Source) && (string.IsNullOrEmpty(ctx.F.Activite) || l.Activite == ctx.F.Activite)).ToList();
        await Nommer(ctx, lignes.Select(l => l.ClientId), ct);
        string Commercial(LigneChiffreAffaires l) => ctx.Projet(l.ProjetId)?.CommercialNom ?? (l.Source == SourcesPieces.Negoce ? "Ventes directes" : "Sans commercial");
        var regroupement = ctx.F.Choix ?? "piece";
        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            I("Chiffre d'affaires HT", T.Montant, lignes.Sum(l => l.MontantHT)), I("Chiffre d'affaires TTC", T.Montant, lignes.Sum(l => l.MontantTTC)),
            I("Factures", T.Entier, lignes.Count(l => l.Type == TypesPiece.Facture)), I("Avoirs TTC", T.Montant, -lignes.Where(l => l.Type == TypesPiece.Avoir).Sum(l => l.MontantTTC)),
        ];
        if (regroupement == "piece")
            return (indicateurs, [new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 1), Col("numero", "Pièce", T.Texte, 1.6), Col("type", "Type", T.Texte, 0.9), Col("client", "Client", T.Texte, 2.4),
                Col("projet", "Projet", T.Texte, 1.5), Col("entite", "Société", T.Entite, 0.9), Col("activite", "Activité", T.Texte, 1.4), Col("commercial", "Commercial", T.Texte, 1.5),
                Col("ht", "Montant HT", T.Montant, 1.5, true), Col("ttc", "Montant TTC", T.Montant, 1.5, true),
            ], lignes.Select(l => L(new Dictionary<string, object?>
            {
                ["date"] = l.Date, ["numero"] = l.Numero, ["type"] = l.Type == TypesPiece.Avoir ? "Avoir" : "Facture", ["client"] = ctx.Nom(l.ClientId),
                ["projet"] = ctx.CodeProjet(l.ProjetId, l.Source), ["entite"] = l.Entite, ["activite"] = ctx.LibelleActivite(l.Activite), ["commercial"] = Commercial(l),
                ["ht"] = l.MontantHT, ["ttc"] = l.MontantTTC,
            }, LienProjet(l.ProjetId), l.Entite)).ToList(), "Aucune facture sur la période.")]);
        Func<LigneChiffreAffaires, string> cle = regroupement switch
        {
            "mois" => l => l.Date.ToString("yyyy-MM"),
            "client" => l => ctx.Nom(l.ClientId),
            "activite" => l => ctx.LibelleActivite(l.Activite),
            "entite" => l => CatalogueEtats.LibelleEntite(l.Entite),
            _ => Commercial,
        };
        var titre = ctx.Def.Choix!.Options.First(o => o.Key == regroupement).Value.Replace("Par ", "");
        var groupes = lignes.GroupBy(cle).Select(g => L(new Dictionary<string, object?>
        {
            ["groupe"] = regroupement == "mois" ? new DateOnly(int.Parse(g.Key[..4]), int.Parse(g.Key[5..]), 1).ToString("MMMM yyyy", new System.Globalization.CultureInfo("fr-FR")) : g.Key,
            ["cle"] = g.Key, ["pieces"] = g.Count(), ["ht"] = g.Sum(l => l.MontantHT), ["ttc"] = g.Sum(l => l.MontantTTC),
        })).OrderBy(l => regroupement == "mois" ? l.Valeurs["cle"] as string : null).ThenByDescending(l => regroupement == "mois" ? 0 : (decimal)l.Valeurs["ht"]!).ToList();
        var totalHt = lignes.Sum(l => l.MontantHT);
        foreach (var g in groupes) ((Dictionary<string, object?>)g.Valeurs)["part"] = totalHt == 0 ? null : Math.Round((decimal)g.Valeurs["ht"]! * 100 / totalHt, 1);
        return (indicateurs, [new SectionEtat(null,
        [
            Col("groupe", char.ToUpper(titre[0]) + titre[1..], T.Texte, 3), Col("pieces", "Pièces", T.Entier, 0.9, true), Col("ht", "Montant HT", T.Montant, 1.6, true),
            Col("ttc", "Montant TTC", T.Montant, 1.6, true), Col("part", "Part du HT", T.Pourcentage, 1),
        ], groupes, "Aucune facture sur la période.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Devis(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var dansPeriode = (await src.DevisProjetsAsync(projets.Select(p => p.Id).ToList(), ct))
            .Where(d => d.Etat != "remplace")
            // Un brouillon n'a pas encore de date de remise : il compte dans les devis en cours quelle que soit la période.
            .Where(d => (d.EnvoyeLe ?? d.ValideLe) is not { } date || (DateOnly.FromDateTime(date) >= ctx.Du && DateOnly.FromDateTime(date) <= ctx.Au)).ToList();
        var liste = dansPeriode.Where(d => (ctx.F.Choix ?? "en_cours") switch
        {
            "en_cours" => d.Etat is "brouillon" or "envoye" or "expire",
            "valide" => d.Etat == "valide",
            "annule" => d.Etat == "annule",
            _ => true,
        }).OrderByDescending(d => d.EnvoyeLe ?? d.ValideLe ?? DateTime.MaxValue).ToList();
        await Nommer(ctx, liste.Select(d => d.ClientId), ct);
        var enCours = dansPeriode.Where(d => d.Etat is "envoye" or "expire").ToList();
        return (
        [
            I("Devis listés", T.Entier, liste.Count), I("Montant HT listé", T.Montant, liste.Sum(d => d.MontantHT)),
            I("En attente du client", T.Entier, enCours.Count), I("Montant en attente HT", T.Montant, enCours.Sum(d => d.MontantHT)),
            I("Brouillons", T.Entier, dansPeriode.Count(d => d.Etat == "brouillon")),
            I("Taux de transformation", T.Pourcentage, Calculs.TauxTransformation(dansPeriode.Select(d => d.Etat))),
        ], [SectionDevis(null, ctx, liste)]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> DemandesDevis(Ctx ctx, CancellationToken ct)
    {
        var toutes = (await src.DemandesDevisAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(d => ctx.F.Commercial is not { } c || d.CommercialId == c).ToList();
        var liste = toutes.Where(d => string.IsNullOrEmpty(ctx.F.Choix) || d.Statut == ctx.F.Choix).OrderByDescending(d => d.CreeLe).ToList();
        var decidees = toutes.Where(d => d.DelaiJours is not null).ToList();
        return (
        [
            I("Demandes", T.Entier, toutes.Count), I("En attente", T.Entier, toutes.Count(d => d.Statut == "en_attente")),
            I("En retard", T.Entier, toutes.Count(d => d.EnRetard), toutes.Any(d => d.EnRetard)), I("Validées", T.Entier, toutes.Count(d => d.Statut == "validee")),
            I("Délai moyen de réponse", T.Jours, decidees.Count == 0 ? null : Math.Round(decidees.Average(d => d.DelaiJours!.Value), 1)),
        ], [SectionDemandes(null, ctx, liste)]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Reclamations(Ctx ctx, CancellationToken ct)
    {
        var toutes = (await src.ReclamationsAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(r => ctx.F.Client is not { } c || r.PartenaireId == c).ToList();
        var liste = toutes.Where(r => ctx.F.Choix switch { "ouvertes" => r.Etape != "cloturee", "cloturees" => r.Etape == "cloturee", _ => true })
            .OrderByDescending(r => r.DateReception).ToList();
        var horsDelai = toutes.Count(r => r.Etape != "cloturee" && r.Echeance is { } e && e < DateTime.UtcNow);
        return (
        [
            I("Réclamations", T.Entier, toutes.Count), I("Ouvertes", T.Entier, toutes.Count(r => r.Etape != "cloturee")),
            I("Hors délai", T.Entier, horsDelai, horsDelai > 0), I("Clôturées", T.Entier, toutes.Count(r => r.Etape == "cloturee")),
            I("Relances", T.Entier, toutes.Sum(r => r.Relances)),
        ], [SectionReclamations(null, ctx, liste)]);
    }

    // ---------------------------------------------------------------- Exécution

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> NonLivres(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var commandes = await src.CommandesAsync(projets.Select(p => p.Id).ToList(), ct);
        var livraisons = await src.LivraisonsAsync(commandes.Keys.ToList(), ct);
        var nonLivres = projets.Select(p => (P: p, N: Calculs.NonLivre(commandes.GetValueOrDefault(p.Id), livraisons.GetValueOrDefault(p.Id))))
            .Where(x => x.N is not null).ToList();
        await Nommer(ctx, nonLivres.Select(x => x.P.ClientId), ct);
        var lignes = nonLivres.Select(x => L(new Dictionary<string, object?>
        {
            ["code"] = x.P.Code, ["libelle"] = x.P.Libelle, ["client"] = ctx.Nom(x.P.ClientId), ["entite"] = x.P.Entite, ["activite"] = x.P.ActiviteLibelle,
            ["statut"] = x.P.StatutLibelle, ["commandees"] = x.N!.ZonesCommandees, ["livrees"] = x.N.ZonesLivrees, ["restantes"] = x.N.ZonesRestantes,
            ["commande"] = x.N.CommandeHT, ["livre"] = x.N.LivreHT, ["reste"] = x.N.ResteHT,
        }, LienProjet(x.P.Id), x.P.Entite)).ToList();

        var ventes = (string.IsNullOrEmpty(ctx.F.Activite) || ctx.F.Activite == CatalogueEtats.VenteDirecte) && ctx.F.Commercial is null
            ? (await src.CommandesVenteAsync(ctx.F.Entite, ct)).Where(c => c.Etat != "annule" && !c.EntierementLivree && (ctx.F.Client is not { } cl || c.ClientId == cl)).ToList() : [];
        await Nommer(ctx, ventes.Select(v => v.ClientId), ct);
        var sectionVentes = new SectionEtat("Commandes de vente directe pas entièrement livrées",
        [
            Col("numero", "Commande", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("client", "Client", T.Texte, 2.6), Col("entite", "Société", T.Entite, 0.9),
            Col("commande", "Commandé HT", T.Montant, 1.5, true), Col("livre", "Livré HT", T.Montant, 1.5, true), Col("reste", "Reste à livrer HT", T.Montant, 1.5, true),
        ], ventes.Select(v => L(new Dictionary<string, object?>
        {
            ["numero"] = v.Numero, ["date"] = v.Date, ["client"] = ctx.Nom(v.ClientId), ["entite"] = v.Entite, ["commande"] = v.TotalHT, ["livre"] = v.LivreHT,
            ["reste"] = Math.Max(0, v.TotalHT - v.LivreHT),
        }, null, v.Entite)).ToList(), "Aucune commande de vente directe en attente de livraison.");
        return (
        [
            I("Projets non livrés", T.Entier, lignes.Count), I("Zones à livrer", T.Entier, nonLivres.Sum(x => x.N!.ZonesRestantes)),
            I("Reste à livrer HT (projets)", T.Montant, nonLivres.Sum(x => x.N!.ResteHT)), I("Commandes de vente à livrer", T.Entier, ventes.Count),
            I("Reste à livrer HT (ventes)", T.Montant, ventes.Sum(v => Math.Max(0, v.TotalHT - v.LivreHT))),
        ],
        [
            new SectionEtat("Projets", [
                Col("code", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.4), Col("client", "Client", T.Texte, 2.2), Col("entite", "Société", T.Entite, 0.9),
                Col("activite", "Activité", T.Texte, 1.3), Col("statut", "Statut", T.Texte, 1.2), Col("commandees", "Zones commandées", T.Entier, 1, true),
                Col("livrees", "Zones livrées", T.Entier, 1, true), Col("restantes", "Zones à livrer", T.Entier, 1, true),
                Col("commande", "Commandé HT", T.Montant, 1.5, true), Col("livre", "Livré HT", T.Montant, 1.5, true), Col("reste", "Reste à livrer HT", T.Montant, 1.5, true),
            ], lignes, "Tous les projets commandés sont livrés."),
            sectionVentes,
        ]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Avancement(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet)
            .Where(p => string.IsNullOrEmpty(ctx.F.Choix) || p.Statut == ctx.F.Choix).ToList();
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        var lignes = projets.Select(p => L(new Dictionary<string, object?>
        {
            ["code"] = p.Code, ["libelle"] = p.Libelle, ["client"] = ctx.Nom(p.ClientId), ["entite"] = p.Entite, ["activite"] = p.ActiviteLibelle,
            ["statut"] = p.StatutLibelle + (p.Bloque ? " (bloqué)" : ""), ["zones"] = p.Zones.Count, ["commencees"] = p.Zones.Count(z => z.Commencee),
            ["terminees"] = p.Zones.Count(z => z.Terminee), ["surface"] = p.Surface, ["surfaceTerminee"] = p.Zones.Where(z => z.Terminee).Sum(z => z.Surface),
            ["avancement"] = Calculs.Avancement(p.Zones),
        }, LienProjet(p.Id), p.Entite)).ToList();
        var parEtape = projets.SelectMany(p => p.Zones.Select(z => (p.ActiviteLibelle, Etape: z.EtapeCourante ?? "Terminée", z.EtapesFaites, z.Surface)))
            .GroupBy(x => (x.ActiviteLibelle, x.Etape))
            .OrderBy(g => g.Key.ActiviteLibelle).ThenBy(g => g.Min(x => x.EtapesFaites))
            .Select(g => L(new Dictionary<string, object?>
            {
                ["activite"] = g.Key.ActiviteLibelle, ["etape"] = g.Key.Etape, ["zones"] = g.Count(), ["surface"] = g.Sum(x => x.Surface),
            })).ToList();
        var zones = projets.SelectMany(p => p.Zones).ToList();
        return (
        [
            I("Projets", T.Entier, projets.Count), I("Zones", T.Entier, zones.Count), I("Zones commencées", T.Entier, zones.Count(z => z.Commencee)),
            I("Zones terminées", T.Entier, zones.Count(z => z.Terminee)), I("Surface terminée", T.Surface, zones.Where(z => z.Terminee).Sum(z => z.Surface)),
            I("Avancement global", T.Pourcentage, Calculs.Avancement(zones)),
        ],
        [
            new SectionEtat("Projets", [
                Col("code", "Projet", T.Texte, 1.6), Col("libelle", "Libellé", T.Texte, 2.5), Col("client", "Client", T.Texte, 2.2), Col("entite", "Société", T.Entite, 0.9),
                Col("activite", "Activité", T.Texte, 1.3), Col("statut", "Statut", T.Texte, 1.3), Col("zones", "Zones", T.Entier, 0.8, true),
                Col("commencees", "Commencées", T.Entier, 1, true), Col("terminees", "Terminées", T.Entier, 1, true), Col("surface", "Surface (m²)", T.Surface, 1.2, true),
                Col("surfaceTerminee", "Surface terminée", T.Surface, 1.2, true), Col("avancement", "Avancement", T.Pourcentage, 1),
            ], lignes, "Aucun projet pour ces filtres."),
            new SectionEtat("Zones par étape à faire", [Col("activite", "Activité", T.Texte, 2), Col("etape", "Étape à faire", T.Texte, 3),
                Col("zones", "Zones", T.Entier, 1, true), Col("surface", "Surface (m²)", T.Surface, 1.3, true)], parEtape, "Aucune zone."),
        ]);
    }

    // ---------------------------------------------------------------- Négoce et stock

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> VentesDirectes(Ctx ctx, CancellationToken ct)
    {
        var commandes = (await src.CommandesVenteAsync(ctx.F.Entite, ct))
            .Where(c => c.Date >= ctx.Du && c.Date <= ctx.Au && (ctx.F.Client is not { } cl || c.ClientId == cl))
            .Where(c => ctx.F.Choix switch
            {
                "en_cours" => c.Etat != "annule" && !c.EntierementLivree,
                "livrees" => c.Etat != "annule" && c.EntierementLivree,
                "annulees" => c.Etat == "annule",
                _ => true,
            }).OrderByDescending(c => c.Date).ToList();
        await Nommer(ctx, commandes.Select(c => c.ClientId), ct);
        var ca = (await src.ChiffreAffairesAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(l => l.Source == SourcesPieces.Negoce && (ctx.F.Client is not { } c || l.ClientId == c)).ToList();
        var actives = commandes.Where(c => c.Etat != "annule").ToList();
        return (
        [
            I("Commandes", T.Entier, commandes.Count), I("Commandé HT", T.Montant, actives.Sum(c => c.TotalHT)), I("Livré HT", T.Montant, actives.Sum(c => c.LivreHT)),
            I("Facturé HT", T.Montant, actives.Sum(c => c.FactureHT)), I("Chiffre d'affaires HT de la période", T.Montant, ca.Sum(l => l.MontantHT)),
        ], [new SectionEtat(null,
        [
            Col("numero", "Commande", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("client", "Client", T.Texte, 2.6), Col("entite", "Société", T.Entite, 0.9),
            Col("etat", "État", T.Texte, 1.1), Col("commande", "Commandé HT", T.Montant, 1.5, true), Col("livre", "Livré HT", T.Montant, 1.5, true),
            Col("resteLivrer", "Reste à livrer", T.Montant, 1.5, true), Col("facture", "Facturé HT", T.Montant, 1.5, true), Col("resteFacturer", "Reste à facturer", T.Montant, 1.5, true),
        ], commandes.Select(c =>
        {
            var annule = c.Etat == "annule";
            return L(new Dictionary<string, object?>
            {
                ["numero"] = c.Numero, ["date"] = c.Date, ["client"] = ctx.Nom(c.ClientId), ["entite"] = c.Entite,
                ["etat"] = annule ? "Annulée" : c.EntierementLivree ? "Livrée" : EtatsVente.GetValueOrDefault(c.Etat, c.Etat),
                ["commande"] = annule ? 0m : c.TotalHT, ["livre"] = c.LivreHT, ["resteLivrer"] = annule ? 0m : Math.Max(0, c.TotalHT - c.LivreHT), ["facture"] = c.FactureHT,
                ["resteFacturer"] = annule ? 0m : Math.Max(0, c.TotalHT - c.FactureHT),
            }, null, c.Entite);
        }).ToList(), "Aucune commande de vente directe sur la période.")]);
    }

    private async Task<(IReadOnlyList<IndicateurEtat>, IReadOnlyList<SectionEtat>)> Achats(Ctx ctx, CancellationToken ct)
    {
        var achats = (await src.AchatsAsync(ctx.Du, ctx.Au, ctx.F.Entite, ct)).Where(a => string.IsNullOrEmpty(ctx.F.Choix) || a.Etat == ctx.F.Choix)
            .OrderByDescending(a => a.Date).ToList();
        var actifs = achats.Where(a => a.Etat != "annulee").ToList();
        return (
        [
            I("Commandes d'achat", T.Entier, achats.Count), I("Montant TTC", T.Montant, actifs.Sum(a => a.TotalTTC)), I("Payé", T.Montant, actifs.Sum(a => a.Paye)),
            I("Reste à payer", T.Montant, actifs.Sum(a => a.Reste), actifs.Sum(a => a.Reste) > 0), I("En attente de réception", T.Entier, achats.Count(a => a.Etat is "en_attente" or "partielle")),
        ], [new SectionEtat(null,
        [
            Col("numero", "Commande", T.Texte, 1.6), Col("date", "Date", T.Date, 1), Col("fournisseur", "Fournisseur", T.Texte, 2.8), Col("entite", "Société", T.Entite, 0.9),
            Col("etat", "État", T.Texte, 1.4), Col("cession", "Cession", T.Texte, 0.8), Col("total", "Montant TTC", T.Montant, 1.5, true), Col("paye", "Payé", T.Montant, 1.5, true),
            Col("reste", "Reste à payer", T.Montant, 1.5, true),
        ], achats.Select(a => L(new Dictionary<string, object?>
        {
            ["numero"] = a.Numero, ["date"] = a.Date, ["fournisseur"] = a.Fournisseur, ["entite"] = a.Entite, ["etat"] = EtatsAchat.GetValueOrDefault(a.Etat, a.Etat),
            ["cession"] = a.Cession ? "Oui" : "", ["total"] = a.Etat == "annulee" ? 0m : a.TotalTTC, ["paye"] = a.Paye, ["reste"] = a.Reste,
        }, "/achats-stock/commandes", a.Entite)).ToList(), "Aucune commande d'achat sur la période.")]);
    }
}
