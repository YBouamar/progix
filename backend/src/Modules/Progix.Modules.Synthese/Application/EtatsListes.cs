using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;
using T = Progix.Modules.Synthese.Domain.TypesColonne;
using Res = (System.Collections.Generic.IReadOnlyList<Progix.Modules.Synthese.Domain.IndicateurEtat> Indicateurs,
    System.Collections.Generic.IReadOnlyList<Progix.Modules.Synthese.Domain.SectionEtat> Sections);

namespace Progix.Modules.Synthese.Application;

/// <summary>
/// États de la « Liste des états » du Centre d'infos (2026-12-20), calqués sur l'ancien logiciel de l'entreprise et adaptés à PROGIX : le produit est
/// la dalle (post-tension), la zone (autres activités) ou l'article (ventes directes et stock) ; l'article est la référence de la dalle ou de la zone,
/// le code de l'article ; la quantité la surface en m², la quantité du devis (forfait, ml...) ou celle de l'article ; le projet attaché le libellé du
/// projet. Les calculs reprennent ceux de la synthèse (situation financière, imputation des règlements, valorisation des bons) ; les cessions entre
/// sociétés du groupe sont écartées des pièces de vente, comme du chiffre d'affaires et des créances (D18).
/// </summary>
public partial class Constructeur
{
    private const string M2 = "m²";

    private static string NomClient(Ctx ctx, Guid id, string? defaut = null) => ctx.Nom(id) is { Length: > 0 } n ? n : defaut ?? "";

    /// <summary>Projet attaché : le libellé du projet, son code à défaut, « Vente directe » pour une vente sans projet.</summary>
    private static string Attache(Ctx ctx, Guid? projetId, string? code = null, string source = SourcesPieces.Projets) =>
        ctx.Projet(projetId) is { } p ? (string.IsNullOrWhiteSpace(p.Libelle) ? p.Code : p.Libelle)
        : !string.IsNullOrWhiteSpace(code) ? code : source == SourcesPieces.Negoce ? "Vente directe" : "";

    private static string? CommercialDe(Ctx ctx, Guid? projetId) => ctx.Projet(projetId)?.CommercialNom;

    /// <summary>Désignation d'une dalle ou d'une zone : son emplacement (« Plancher haut RDC »), à défaut « Dalle post-tension » ou « Zone » de l'activité.</summary>
    private static string Designation(string? emplacement, ProjetSynthese? p) =>
        !string.IsNullOrWhiteSpace(emplacement) ? emplacement.Trim()
        : p is null || p.Activite == "post_tension" ? "Dalle post-tension" : $"Zone {p.ActiviteLibelle}";

    /// <summary>Critères « Famille produit », « Nom du produit » et « Mesure » appliqués à un produit (une dalle ou une zone n'a pas de famille).</summary>
    private static bool ProduitRetenu(Ctx ctx, string? article, string? produit, string? famille, string? mesure) =>
        CalculsListes.Contient(ctx.F.Produit, article, produit)
        && (string.IsNullOrWhiteSpace(ctx.F.Famille) || CalculsListes.Simple(famille) == CalculsListes.Simple(ctx.F.Famille))
        && (string.IsNullOrWhiteSpace(ctx.F.Mesure) || CalculsListes.Simple(mesure) == CalculsListes.Simple(ctx.F.Mesure));

    private static bool Tva(Ctx ctx, FactureSynthese f) => ctx.F.Tva is not { } t || f.TauxTva == t;

    private static bool NumeroFacture(Ctx ctx, FactureSynthese f) => CalculsListes.Contient(ctx.F.Facture, f.Numero);

    private static string StatutFacture(FactureSynthese f, DateOnly jour) =>
        f.Annulee ? "Annulée" : f.Reste <= 0 ? "Payée" : f.Echeance < jour ? "En retard" : f.Regle > 0 ? "Partielle" : "Impayée";

    /// <summary>
    /// Factures retenues par les critères communs (société par la source, client, projet, activité, commercial, période, facture n°, taux de TVA),
    /// cessions exclues.
    /// </summary>
    private async Task<List<FactureSynthese>> Factures(Ctx ctx, CancellationToken ct, bool periode = true)
    {
        var l = (await src.FacturesAsync(ctx.F.Entite, ct))
            .Where(f => !f.Cession && ctx.Retenu(f.ClientId, f.ProjetId, f.Source) && (!periode || CalculsListes.Dans(f.Date, ctx.F.Du, ctx.F.Au))
                && NumeroFacture(ctx, f) && Tva(ctx, f))
            .ToList();
        await Nommer(ctx, l.Select(f => f.ClientId), ct);
        return l;
    }

    /// <summary>Bons retenus par les critères communs (dates de livraison comprises), cessions exclues.</summary>
    private async Task<List<BonSynthese>> Bons(Ctx ctx, CancellationToken ct)
    {
        var l = (await src.BonsAsync(ctx.F.Entite, ct))
            .Where(b => !b.Cession && ctx.Retenu(b.ClientId, b.ProjetId, b.Source) && CalculsListes.Dans(b.Date, ctx.F.LivDu, ctx.F.LivAu)).ToList();
        await Nommer(ctx, l.Select(b => b.ClientId), ct);
        return l;
    }

    /// <summary>Ordre par défaut des pièces livrées : date de livraison si la case est cochée, sinon numéro du bon.</summary>
    private static IEnumerable<BonSynthese> OrdreBons(Ctx ctx, IEnumerable<BonSynthese> bons) =>
        ctx.F.TriLivraison ? bons.OrderBy(b => b.Date).ThenBy(b => b.Numero) : bons.OrderBy(b => b.Numero, StringComparer.Ordinal).ThenBy(b => b.Date);

    private static IndicateurEtat Nb(string libelle, int n) => I(libelle, T.Entier, n);

    // ---------------------------------------------------------------- Liste des projets

    private async Task<Res> ListeProjets(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet)
            .Where(p => (string.IsNullOrEmpty(ctx.F.Choix) || p.Statut == ctx.F.Choix) && CalculsListes.Dans(p.DateCreation, ctx.F.Du, ctx.F.Au)).ToList();
        var commandes = await src.CommandesAsync(projets.Select(p => p.Id).ToList(), ct);
        // Projet confirmé : il a au moins un devis validé.
        if (ctx.F.Confirme is { } conf) projets = projets.Where(p => commandes.ContainsKey(p.Id) == conf).ToList();
        var situations = await src.SituationsAsync(projets.Select(p => p.Id).ToList(), ct);
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        var lignes = projets.OrderBy(p => ctx.Nom(p.ClientId), StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Code).Select(p =>
        {
            var s = situations.GetValueOrDefault(p.Id);
            return L(new Dictionary<string, object?>
            {
                ["client"] = ctx.Nom(p.ClientId), ["code"] = p.Code, ["libelle"] = p.Libelle, ["commercial"] = p.CommercialNom, ["entite"] = p.Entite,
                ["activite"] = p.ActiviteLibelle, ["statut"] = p.StatutLibelle + (p.Bloque ? " (bloqué)" : ""), ["date"] = p.DateCreation, ["surface"] = p.Surface,
                ["commande"] = s?.CommandeTTC ?? 0, ["facture"] = s?.FactureTTC ?? 0, ["encaisse"] = s?.EncaisseTTC ?? 0, ["reste"] = s?.ResteDu ?? 0,
            }, LienProjet(p.Id), p.Entite);
        }).ToList();
        decimal S(string c) => lignes.Sum(l => Calculs.EnDecimal(l.Valeurs[c]));
        return ([Nb("Projets", lignes.Count), I("Surface", T.Surface, S("surface")), I("Devis validés TTC", T.Montant, S("commande")),
                I("Encaissé", T.Montant, S("encaisse")), I("Reste dû", T.Montant, S("reste"), S("reste") > 0)],
        [
            new SectionEtat(null,
            [
                Col("client", "Client", T.Texte, 2.2), Col("code", "Projet", T.Texte, 1.4), Col("libelle", "Projet attaché", T.Texte, 2.1),
                Col("commercial", "Commercial", T.Texte, 1.2), Col("entite", "Société", T.Entite, 0.8), Col("activite", "Activité", T.Texte, 1.1),
                Col("statut", "Statut", T.Texte, 1.1), Col("date", "Créé le", T.Date, 0.9), Col("surface", "Surface (m²)", T.Surface, 1, true),
                Col("commande", "Devis validés TTC", T.Montant, 1.35, true), Col("facture", "Facturé TTC", T.Montant, 1.35, true),
                Col("encaisse", "Encaissé", T.Montant, 1.35, true), Col("reste", "Reste dû", T.Montant, 1.35, true),
            ], lignes, "Aucun projet pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des factures

    private async Task<Res> ListeFactures(Ctx ctx, CancellationToken ct)
    {
        var factures = (await Factures(ctx, ct)).OrderBy(f => NomClient(ctx, f.ClientId, f.ClientNom), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(f => f.Date).ThenBy(f => f.Numero).ToList();
        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            Nb("Factures", factures.Count), I("Montant HT", T.Montant, factures.Sum(f => f.NetHT)), I("Montant TTC", T.Montant, factures.Sum(f => f.TotalTTC)),
            I("Avoirs TTC", T.Montant, factures.Sum(f => f.AvoirsTTC)), I("Solde dû", T.Montant, factures.Where(f => !f.Annulee).Sum(f => Math.Max(0, f.Reste))),
        ];
        if (ctx.F.Detail)
        {
            var lignes = factures.SelectMany(f => LignesProduits(ctx, f)).ToList();
            return (indicateurs, [new SectionEtat(null, ColonnesProduitsFactures, lignes, "Aucune facture pour ces critères.")]);
        }
        return (indicateurs,
        [
            new SectionEtat(null,
            [
                Col("client", "Client", T.Texte, 2.2), Col("numero", "Facture n°", T.Texte, 1.45), Col("date", "Date", T.Date, 0.85), Col("echeance", "Échéance", T.Date, 0.85),
                Col("projet", "Projet attaché", T.Texte, 1.8), Col("commercial", "Commercial", T.Texte, 1.2), Col("entite", "Société", T.Entite, 0.75),
                Col("ht", "Montant HT", T.Montant, 1.25, true), Col("tva", "TVA %", T.Nombre, 0.6), Col("ttc", "Montant TTC", T.Montant, 1.25, true),
                Col("avoirs", "Avoirs", T.Montant, 1.1, true), Col("regle", "Montant réglé", T.Montant, 1.25, true), Col("solde", "Solde dû", T.Montant, 1.25, true),
                Col("statut", "Statut", T.Texte, 0.9),
            ], factures.Select(f => L(new Dictionary<string, object?>
            {
                ["client"] = NomClient(ctx, f.ClientId, f.ClientNom), ["numero"] = f.Numero, ["date"] = f.Date, ["echeance"] = f.Echeance,
                ["projet"] = Attache(ctx, f.ProjetId, f.ProjetCode, f.Source), ["commercial"] = CommercialDe(ctx, f.ProjetId), ["entite"] = f.Entite, ["ht"] = f.NetHT,
                ["tva"] = f.TauxTva, ["ttc"] = f.TotalTTC, ["avoirs"] = f.AvoirsTTC, ["regle"] = f.Regle, ["solde"] = f.Annulee ? 0m : f.Reste,
                ["statut"] = StatutFacture(f, ctx.Jour),
            }, LienProjet(f.ProjetId), f.Entite)).ToList(), "Aucune facture pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- État des factures / règlements

    private async Task<Res> FacturesReglements(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var situations = await src.SituationsAsync(projets.Select(p => p.Id).ToList(), ct);
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        // Projets qui ont au moins une facture ou un règlement ; solde = reste des factures non annulées (situation financière).
        var lignes = projets.Select(p => (P: p, S: situations.GetValueOrDefault(p.Id)))
            .Where(x => x.S is not null && (x.S.FactureTTC != 0 || x.S.EncaisseTTC != 0 || x.S.EffetsEnAttente != 0))
            .Where(x => ctx.F.Solde is not { } min || x.S!.ResteSurFactures >= min)
            .OrderBy(x => ctx.Nom(x.P.ClientId), StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.P.Code)
            .Select(x => L(new Dictionary<string, object?>
            {
                ["client"] = ctx.Nom(x.P.ClientId), ["code"] = x.P.Code, ["libelle"] = x.P.Libelle, ["commercial"] = x.P.CommercialNom, ["entite"] = x.P.Entite,
                ["facture"] = x.S!.FactureTTC, ["avoirs"] = x.S.AvoirsTTC, ["net"] = x.S.FactureTTC - x.S.AvoirsTTC, ["encaisse"] = x.S.EncaisseTTC,
                ["effets"] = x.S.EffetsEnAttente, ["solde"] = x.S.ResteSurFactures,
            }, LienProjet(x.P.Id), x.P.Entite)).ToList();
        decimal S(string c) => lignes.Sum(l => Calculs.EnDecimal(l.Valeurs[c]));
        return ([Nb("Projets", lignes.Count), I("Net facturé TTC", T.Montant, S("net")), I("Encaissé", T.Montant, S("encaisse")),
                I("Effets non échus", T.Montant, S("effets")), I("Reste sur factures", T.Montant, S("solde"), S("solde") > 0)],
        [
            new SectionEtat(null,
            [
                Col("client", "Client", T.Texte, 2.4), Col("code", "Projet", T.Texte, 1.4), Col("libelle", "Projet attaché", T.Texte, 2.2),
                Col("commercial", "Commercial", T.Texte, 1.2), Col("entite", "Société", T.Entite, 0.8), Col("facture", "Facturé TTC", T.Montant, 1.35, true),
                Col("avoirs", "Avoirs TTC", T.Montant, 1.2, true), Col("net", "Net facturé", T.Montant, 1.35, true), Col("encaisse", "Encaissé", T.Montant, 1.35, true),
                Col("effets", "Effets non échus", T.Montant, 1.25, true), Col("solde", "Reste sur factures", T.Montant, 1.35, true),
            ], lignes, "Aucune facture ni aucun règlement pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des factures non soldées

    private async Task<Res> FacturesNonSoldees(Ctx ctx, CancellationToken ct)
    {
        var factures = CalculsListes.NonSoldees(await Factures(ctx, ct), ctx.Jour, ctx.F.Choix)
            .Where(f => ctx.F.Solde is not { } min || f.Reste >= min)
            .OrderBy(f => NomClient(ctx, f.ClientId, f.ClientNom), StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Date).ThenBy(f => f.Numero).ToList();
        var echues = factures.Where(f => Calculs.Retard(f.Echeance, ctx.Jour) > 0).ToList();
        return (
        [
            Nb("Factures", factures.Count), I("Solde dû", T.Montant, factures.Where(f => f.Reste > 0).Sum(f => f.Reste)),
            I("Dont échu", T.Montant, echues.Where(f => f.Reste > 0).Sum(f => f.Reste), echues.Any(f => f.Reste > 0)),
            I("Dont trop-perçus", T.Montant, factures.Where(f => f.Reste < 0).Sum(f => f.Reste)),
            I("Dont effets non échus", T.Montant, factures.Sum(f => f.EffetsEnAttente)),
        ],
        [
            new SectionEtat(null,
            [
                Col("client", "Client", T.Texte, 2.8), Col("numero", "Facture n°", T.Texte, 1.45), Col("date", "Date", T.Date, 0.85),
                Col("echeance", "Échéance", T.Date, 0.85), Col("montant", "Montant facture", T.Montant, 1.3, true), Col("avoirs", "Avoirs", T.Montant, 1.1, true),
                Col("regle", "Montant réglé", T.Montant, 1.3, true), Col("effets", "Dont effets non échus", T.Montant, 1.2, true),
                Col("solde", "Solde dû", T.Montant, 1.3, true), Col("tva", "TVA %", T.Nombre, 0.6), Col("commercial", "Nom du commercial", T.Texte, 1.5),
                Col("entite", "Société", T.Entite, 0.75),
            ], factures.Select(f => L(new Dictionary<string, object?>
            {
                ["client"] = NomClient(ctx, f.ClientId, f.ClientNom), ["numero"] = f.Numero, ["date"] = f.Date, ["echeance"] = f.Echeance, ["montant"] = f.TotalTTC,
                ["avoirs"] = f.AvoirsTTC, ["regle"] = f.Regle, ["effets"] = f.EffetsEnAttente, ["solde"] = f.Reste, ["tva"] = f.TauxTva,
                ["commercial"] = CommercialDe(ctx, f.ProjetId), ["entite"] = f.Entite,
            }, LienProjet(f.ProjetId), f.Entite)).ToList(), "Aucune facture non soldée pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des règlements, détail règlements / factures

    private async Task<List<ReglementSynthese>> ReglementsListe(Ctx ctx, CancellationToken ct)
    {
        // Sans période : tout l'historique.
        var l = (await src.ReglementsDetailAsync(ctx.F.Du ?? DateOnly.MinValue, ctx.F.Au ?? DateOnly.MaxValue, ctx.F.Entite, ct))
            .Where(r => !r.Cession && ctx.Retenu(r.ClientId, r.ProjetId, r.Source) && (ctx.F.Mode is null || r.Mode == ctx.F.Mode)
                && CalculsListes.EtatRetenu(r, ctx.Jour, ctx.F.EtatReglement))
            .ToList();
        await Nommer(ctx, l.Select(r => r.ClientId), ct);
        return l;
    }

    private static Dictionary<string, object?> ValeursReglement(Ctx ctx, ReglementSynthese r) => new()
    {
        ["date"] = r.Date, ["client"] = NomClient(ctx, r.ClientId, r.ClientNom), ["projet"] = Attache(ctx, r.ProjetId, r.ProjetCode, r.Source),
        ["commercial"] = CommercialDe(ctx, r.ProjetId), ["entite"] = r.Entite, ["mode"] = Mode(r.Mode), ["reference"] = r.Reference, ["banque"] = r.Banque,
        ["echeance"] = r.EcheanceEffet, ["recu"] = r.NumeroRecu,
        ["etat"] = CalculsListes.EtatsReglement[CalculsListes.EtatReglement(r, ctx.Jour)], ["montant"] = r.Signe,
    };

    private static List<IndicateurEtat> IndicateursReglements(Ctx ctx, IReadOnlyCollection<ReglementSynthese> l) =>
    [
        Nb("Règlements", l.Count(r => !r.Remboursement)), I("Total reçu", T.Montant, l.Where(r => !r.Remboursement).Sum(r => r.Montant)),
        I("Remboursements", T.Montant, l.Where(r => r.Remboursement).Sum(r => r.Montant)), I("Net", T.Montant, l.Sum(r => r.Signe)),
        I("Dont effets non échus", T.Montant, l.Where(r => r.EnAttente(ctx.Jour)).Sum(r => r.Montant)),
    ];

    private async Task<Res> ListeReglements(Ctx ctx, CancellationToken ct)
    {
        var l = (await ReglementsListe(ctx, ct)).OrderBy(r => r.Date).ToList();
        return (IndicateursReglements(ctx, l),
        [
            new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 0.85), Col("client", "Client", T.Texte, 2.3), Col("projet", "Projet attaché", T.Texte, 1.9),
                Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75), Col("mode", "Mode", T.Texte, 0.85),
                Col("reference", "Référence", T.Texte, 1.1), Col("banque", "Banque", T.Texte, 1.1), Col("echeance", "Échéance effet", T.Date, 0.9),
                Col("recu", "Reçu n°", T.Texte, 1.45), Col("etat", "État", T.Texte, 1.1), Col("montant", "Montant", T.Montant, 1.3, true),
            ], l.Select(r => L(ValeursReglement(ctx, r), LienProjet(r.ProjetId), r.Entite)).ToList(), "Aucun règlement pour ces critères."),
        ]);
    }

    private async Task<Res> DetailReglementsFactures(Ctx ctx, CancellationToken ct)
    {
        var tousReglements = await ReglementsListe(ctx, ct);
        // Factures de toutes les sociétés : un règlement suit les dalles de son projet, ou la facture qu'il paie.
        var factures = (await src.FacturesAsync(null, ct)).Where(f => !f.Annulee).ToList();
        var parProjet = factures.Where(f => f.ProjetId is not null).GroupBy(f => (f.Source, f.ProjetId!.Value)).ToDictionary(g => g.Key, g => g.ToList());
        var parId = factures.ToDictionary(f => f.Id);
        List<FactureSynthese> Reglees(ReglementSynthese r)
        {
            var dalles = r.Dalles.ToHashSet();
            var siennes = r.ProjetId is { } p && dalles.Count > 0 ? parProjet.GetValueOrDefault((r.Source, p)) ?? [] : [];
            var l = siennes.Where(f => f.Dalles.Any(dalles.Contains)).ToList();
            if (r.FactureId is { } id && parId.TryGetValue(id, out var f0) && !l.Contains(f0)) l.Add(f0);
            return l.OrderBy(f => f.Date).ThenBy(f => f.Numero).ToList();
        }
        var l = tousReglements.Select(r => (R: r, F: Reglees(r)))
            .Where(x => string.IsNullOrWhiteSpace(ctx.F.Facture) || x.F.Any(f => CalculsListes.Contient(ctx.F.Facture, f.Numero)))
            .OrderBy(x => x.R.Date).ToList();
        var lignes = l.Select(x =>
        {
            var v = ValeursReglement(ctx, x.R);
            v["factures"] = x.F.Count == 0 ? "Aucune facture" : string.Join(", ", x.F.Select(f => f.Numero));
            return L(v, LienProjet(x.R.ProjetId), x.R.Entite);
        }).ToList();
        var indicateurs = IndicateursReglements(ctx, l.Select(x => x.R).ToList());
        indicateurs.Add(I("Règlements sans facture", T.Montant, l.Where(x => x.F.Count == 0).Sum(x => x.R.Signe)));
        return (indicateurs,
        [
            new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 0.85), Col("client", "Client", T.Texte, 2.2), Col("projet", "Projet attaché", T.Texte, 1.8),
                Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75), Col("mode", "Mode", T.Texte, 0.85),
                Col("reference", "Référence", T.Texte, 1.1), Col("recu", "Reçu n°", T.Texte, 1.45), Col("etat", "État", T.Texte, 1),
                Col("montant", "Montant", T.Montant, 1.3, true), Col("factures", "Factures réglées", T.Texte, 2.2),
            ], lignes, "Aucun règlement pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Produits livrés, listes de BL

    private static readonly ColonneEtat[] ColonnesProduitsLivres =
    [
        Col("client", "Client", T.Texte, 2.1), Col("commercial", "Commercial", T.Texte, 1.3), Col("numero", "N° BL", T.Texte, 1.45),
        Col("date", "Date Liv.", T.Date, 0.85), Col("projet", "Projet attaché", T.Texte, 1.7), Col("article", "N° Article", T.Texte, 1.55),
        Col("produit", "Produits", T.Texte, 1.8), Col("mesure", "Mesure", T.Texte, 0.6), Col("quantite", "Quantité", T.Surface, 0.9, true),
        Col("ht", "Montant HT", T.Montant, 1.2, true), Col("entite", "Société", T.Entite, 0.75),
    ];

    private static IEnumerable<LigneEtat> LignesLivrees(Ctx ctx, BonSynthese b, IReadOnlyDictionary<Guid, string>? factures = null)
    {
        var p = ctx.Projet(b.ProjetId);
        return b.Lignes.Select(l => (L: l, Produit: l.DalleId is null ? l.Produit : Designation(l.Produit, p), Mesure: l.Unite ?? M2))
            .Where(x => ProduitRetenu(ctx, x.L.Article, x.Produit, x.L.Famille, x.Mesure)).Select(x =>
            {
                var v = new Dictionary<string, object?>
                {
                    ["client"] = ctx.Nom(b.ClientId), ["commercial"] = CommercialDe(ctx, b.ProjetId), ["numero"] = b.Numero, ["date"] = b.Date,
                    ["projet"] = Attache(ctx, b.ProjetId, null, b.Source), ["article"] = x.L.Article, ["produit"] = x.Produit, ["mesure"] = x.Mesure,
                    ["quantite"] = x.L.Quantite, ["ht"] = x.L.MontantHT, ["entite"] = b.Entite,
                };
                if (factures is not null) v["facture"] = b.FactureId is { } id ? factures.GetValueOrDefault(id) : null;
                return L(v, LienProjet(b.ProjetId), b.Entite);
            });
    }

    private async Task<Res> ProduitsLivres(Ctx ctx, CancellationToken ct)
    {
        var bons = OrdreBons(ctx, await Bons(ctx, ct)).ToList();
        var lignes = bons.SelectMany(b => LignesLivrees(ctx, b)).ToList();
        return ([Nb("Lignes livrées", lignes.Count), I("Surface livrée (m²)", T.Surface, lignes.Where(l => l.Valeurs["mesure"] as string == M2).Sum(l => Calculs.EnDecimal(l.Valeurs["quantite"]))),
                I("Montant HT", T.Montant, lignes.Sum(l => Calculs.EnDecimal(l.Valeurs["ht"])))],
            [new SectionEtat(null, ColonnesProduitsLivres, lignes, "Aucun produit livré pour ces critères.")]);
    }

    /// <param name="genre">« tous » (liste des BL) ou « non-factures ».</param>
    private async Task<Res> ListeBons(Ctx ctx, CancellationToken ct, string genre)
    {
        var bons = await Bons(ctx, ct);
        var numeros = (await src.FacturesAsync(null, ct)).ToDictionary(f => f.Id, f => f.Numero);
        IEnumerable<BonSynthese> retenus = genre == "non-factures" ? bons.Where(b => b.NonFacture) : bons;
        if (genre == "tous" && !string.IsNullOrWhiteSpace(ctx.F.Facture))
            retenus = retenus.Where(b => b.FactureId is { } id && CalculsListes.Contient(ctx.F.Facture, numeros.GetValueOrDefault(id)));
        var liste = OrdreBons(ctx, retenus).ToList();
        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            Nb("Bons", liste.Count), I("Surface (m²)", T.Surface, liste.Sum(b => b.Surface)), I("Montant HT", T.Montant, liste.Sum(b => b.MontantHT)),
            I("Montant TTC", T.Montant, liste.Sum(b => b.MontantTTC)),
        ];
        var avecFacture = genre == "tous";
        if (ctx.F.Detail)
        {
            var colonnes = ColonnesProduitsLivres.ToList();
            if (avecFacture) colonnes.Add(Col("facture", "Facture n°", T.Texte, 1.45));
            return (indicateurs, [new SectionEtat(null, colonnes, liste.SelectMany(b => LignesLivrees(ctx, b, avecFacture ? numeros : null)).ToList(),
                "Aucun bon de livraison pour ces critères.")]);
        }
        var cols = new List<ColonneEtat>
        {
            Col("numero", "N° BL", T.Texte, 1.45), Col("date", "Date Liv.", T.Date, 0.85), Col("client", "Client", T.Texte, 2.3),
            Col("projet", "Projet attaché", T.Texte, 1.9), Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75),
            Col("lignes", "Produits", T.Entier, 0.7, true), Col("surface", "Surface (m²)", T.Surface, 1, true), Col("ht", "Montant HT", T.Montant, 1.25, true),
            Col("ttc", "Montant TTC", T.Montant, 1.25, true),
        };
        if (avecFacture) cols.Add(Col("facture", "Facture n°", T.Texte, 1.45));
        else cols.Insert(2, Col("age", "Âge", T.Jours, 0.6));
        return (indicateurs,
        [
            new SectionEtat(null, cols, liste.Select(b => L(new Dictionary<string, object?>
            {
                ["numero"] = b.Numero, ["date"] = b.Date, ["age"] = Calculs.Age(b.Date, ctx.Jour), ["client"] = ctx.Nom(b.ClientId),
                ["projet"] = Attache(ctx, b.ProjetId, null, b.Source), ["commercial"] = CommercialDe(ctx, b.ProjetId), ["entite"] = b.Entite, ["lignes"] = b.Lignes.Count,
                ["surface"] = b.Surface, ["ht"] = b.MontantHT, ["ttc"] = b.MontantTTC,
                ["facture"] = b.FactureId is { } id ? numeros.GetValueOrDefault(id) : b.Source == SourcesPieces.Negoce && !b.NonFacture ? "Facturé" : null,
            }, LienProjet(b.ProjetId), b.Entite)).ToList(), genre == "non-factures" ? "Aucun bon livré non facturé." : "Aucun bon de livraison pour ces critères."),
        ]);
    }

    private async Task<Res> BonsFacturesNonRegles(Ctx ctx, CancellationToken ct)
    {
        var bons = await Bons(ctx, ct);
        var factures = await src.FacturesAsync(null, ct);
        var paires = CalculsListes.BlFacturesNonRegles(bons, factures)
            .Where(x => (ctx.F.Solde is not { } min || x.Facture.Reste >= min) && NumeroFacture(ctx, x.Facture)).ToList();
        var ordre = ctx.F.TriLivraison ? paires.OrderBy(x => x.Bon.Date).ThenBy(x => x.Bon.Numero) : paires.OrderBy(x => x.Bon.Numero, StringComparer.Ordinal);
        var liste = ordre.ToList();
        return (
        [
            Nb("Bons", liste.Count), Nb("Factures", liste.Select(x => x.Facture.Id).Distinct().Count()), I("Montant HT des bons", T.Montant, liste.Sum(x => x.Bon.MontantHT)),
            I("Solde dû des factures", T.Montant, liste.DistinctBy(x => x.Facture.Id).Sum(x => x.Facture.Reste)),
        ],
        [
            new SectionEtat(null,
            [
                Col("numero", "N° BL", T.Texte, 1.45), Col("date", "Date Liv.", T.Date, 0.85), Col("client", "Client", T.Texte, 2.3),
                Col("projet", "Projet attaché", T.Texte, 1.9), Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75),
                Col("surface", "Surface (m²)", T.Surface, 1, true), Col("ht", "Montant HT", T.Montant, 1.25, true), Col("facture", "Facture n°", T.Texte, 1.45),
                Col("dateFacture", "Date facture", T.Date, 0.85), Col("soldeFacture", "Solde dû facture", T.Montant, 1.3),
            ], liste.Select(x => L(new Dictionary<string, object?>
            {
                ["numero"] = x.Bon.Numero, ["date"] = x.Bon.Date, ["client"] = ctx.Nom(x.Bon.ClientId), ["projet"] = Attache(ctx, x.Bon.ProjetId, null, x.Bon.Source),
                ["commercial"] = CommercialDe(ctx, x.Bon.ProjetId), ["entite"] = x.Bon.Entite, ["surface"] = x.Bon.Surface, ["ht"] = x.Bon.MontantHT,
                ["facture"] = x.Facture.Numero, ["dateFacture"] = x.Facture.Date, ["soldeFacture"] = x.Facture.Reste,
            }, LienProjet(x.Bon.ProjetId), x.Bon.Entite)).ToList(), "Aucun bon facturé non réglé."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des devis

    private async Task<Res> ListeDevis(Ctx ctx, CancellationToken ct)
    {
        var devis = (await src.DevisAsync(ctx.F.Entite, ct))
            .Select(d => (D: d, Client: d.ClientId ?? ctx.Projet(d.ProjetId)?.ClientId ?? Guid.Empty))
            .Where(x => !x.D.Remplace && CalculsListes.Dans(x.D.DateDevis, ctx.F.Du, ctx.F.Au) && ctx.Retenu(x.Client, x.D.ProjetId, x.D.Source))
            // Devis confirmé : validé (projet) ou accepté (vente directe).
            .Where(x => ctx.F.Confirme is not { } c || x.D.Confirme == c)
            .OrderBy(x => x.D.DateDevis).ThenBy(x => x.D.Numero).ThenBy(x => x.D.Version).ToList();
        await Nommer(ctx, devis.Select(x => x.Client), ct);
        var colonnes = new List<ColonneEtat>
        {
            Col("numero", "Devis n°", T.Texte, 1.5), Col("date", "Date", T.Date, 0.85), Col("client", "Client", T.Texte, 2.3),
            Col("projet", "Projet attaché", T.Texte, 1.9), Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75),
            Col("etat", "État", T.Texte, 0.85), Col("envoye", "Remis le", T.Date, 0.85), Col("valide", "Validé le", T.Date, 0.85),
        };
        if (ctx.F.AvecSurface) colonnes.Add(Col("surface", "Surface (m²)", T.Surface, 1, true));
        colonnes.AddRange([Col("ht", "Montant HT", T.Montant, 1.3, true), Col("ttc", "Montant TTC", T.Montant, 1.3, true)]);
        var lignes = devis.Select(x =>
        {
            var d = x.D;
            return L(new Dictionary<string, object?>
            {
                ["numero"] = (d.Version > 1 ? $"{d.Numero} v{d.Version}" : d.Numero) + (string.IsNullOrWhiteSpace(d.Variante) ? "" : $" ({d.Variante})"),
                ["date"] = d.DateDevis, ["client"] = x.Client == Guid.Empty ? null : ctx.Nom(x.Client), ["projet"] = Attache(ctx, d.ProjetId, null, d.Source),
                ["commercial"] = d.CommercialNom ?? CommercialDe(ctx, d.ProjetId), ["entite"] = d.Entite, ["etat"] = d.EtatLibelle,
                ["envoye"] = d.EnvoyeLe is { } e ? DateOnly.FromDateTime(e) : null, ["valide"] = d.ValideLe is { } v ? DateOnly.FromDateTime(v) : null,
                ["surface"] = d.Surface, ["ht"] = d.NetHT, ["ttc"] = d.TotalTTC,
            }, LienProjet(d.ProjetId), d.Entite);
        }).ToList();
        return ([Nb("Devis", devis.Count), Nb("Confirmés", devis.Count(x => x.D.Confirme)), I("Montant HT", T.Montant, devis.Sum(x => x.D.NetHT)),
                I("Confirmés HT", T.Montant, devis.Where(x => x.D.Confirme).Sum(x => x.D.NetHT)), I("Surface", T.Surface, devis.Sum(x => x.D.Surface))],
            [new SectionEtat(null, colonnes, lignes, "Aucun devis pour ces critères.")]);
    }

    // ---------------------------------------------------------------- Liste des avoirs

    private async Task<Res> ListeAvoirs(Ctx ctx, CancellationToken ct)
    {
        // Période sur la date de l'avoir, pas sur celle de la facture.
        var factures = await Factures(ctx, ct, periode: false);
        var avoirs = factures.SelectMany(f => f.Avoirs.Where(a => !a.Annule && CalculsListes.Dans(a.Date, ctx.F.Du, ctx.F.Au)).Select(a => (F: f, A: a)))
            .OrderBy(x => x.A.Date).ThenBy(x => x.A.Numero).ToList();
        return ([Nb("Avoirs", avoirs.Count), Nb("Dont totaux", avoirs.Count(x => x.A.Total)), I("Montant HT", T.Montant, avoirs.Sum(x => x.A.MontantHT)),
                I("Montant TTC", T.Montant, avoirs.Sum(x => x.A.TotalTTC))],
        [
            new SectionEtat(null,
            [
                Col("numero", "Avoir n°", T.Texte, 1.45), Col("date", "Date", T.Date, 0.85), Col("facture", "Facture n°", T.Texte, 1.45),
                Col("client", "Client", T.Texte, 2.3), Col("projet", "Projet attaché", T.Texte, 1.9), Col("commercial", "Commercial", T.Texte, 1.3),
                Col("entite", "Société", T.Entite, 0.75), Col("type", "Type", T.Texte, 0.8), Col("ht", "Montant HT", T.Montant, 1.3, true),
                Col("tva", "TVA %", T.Nombre, 0.6), Col("ttc", "Montant TTC", T.Montant, 1.3, true),
            ], avoirs.Select(x => L(new Dictionary<string, object?>
            {
                ["numero"] = x.A.Numero, ["date"] = x.A.Date, ["facture"] = x.F.Numero, ["client"] = NomClient(ctx, x.F.ClientId, x.F.ClientNom),
                ["projet"] = Attache(ctx, x.F.ProjetId, x.F.ProjetCode, x.F.Source), ["commercial"] = CommercialDe(ctx, x.F.ProjetId), ["entite"] = x.F.Entite,
                ["type"] = x.A.Total ? "Total" : "Partiel", ["ht"] = x.A.MontantHT, ["tva"] = x.F.TauxTva, ["ttc"] = x.A.TotalTTC,
            }, LienProjet(x.F.ProjetId), x.F.Entite)).ToList(), "Aucun avoir pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des commandés non soldés

    private static readonly ColonneEtat[] ColonnesCommandes =
    [
        Col("client", "Client", T.Texte, 2.3), Col("code", "Projet ou commande", T.Texte, 1.5), Col("libelle", "Projet attaché", T.Texte, 1.9),
        Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75), Col("date", "Commandé le", T.Date, 0.9),
        Col("commande", "Commandé HT", T.Montant, 1.3, true), Col("livre", "Livré HT", T.Montant, 1.3, true),
        Col("resteLivrer", "Reste à livrer HT", T.Montant, 1.3, true), Col("facture", "Facturé HT", T.Montant, 1.3, true),
        Col("resteFacturer", "Reste à facturer HT", T.Montant, 1.3, true),
    ];

    private async Task<Res> CommandesNonSoldees(Ctx ctx, CancellationToken ct)
    {
        var projets = (await src.ProjetsAsync(ctx.F.Entite, ct)).Where(ctx.RetenuProjet).ToList();
        var commandes = await src.CommandesAsync(projets.Select(p => p.Id).ToList(), ct);
        var bons = (await src.BonsAsync(null, ct)).Where(b => b.Source == SourcesPieces.Projets && b.ProjetId is not null)
            .GroupBy(b => b.ProjetId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var factures = (await src.FacturesAsync(null, ct)).Where(f => f.Source == SourcesPieces.Projets && f.ProjetId is not null)
            .GroupBy(f => f.ProjetId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        await Nommer(ctx, projets.Select(p => p.ClientId), ct);
        // Mêmes montants que le carnet de commandes : commandé HT des devis validés, livré HT des bons, facturé HT avoirs déduits.
        var retenus = projets.Where(p => commandes.ContainsKey(p.Id)).Select(p =>
        {
            var c = commandes[p.Id];
            var siens = bons.GetValueOrDefault(p.Id) ?? [];
            var livre = siens.Sum(b => b.MontantHT);
            var facture = (factures.GetValueOrDefault(p.Id) ?? []).Sum(f => f.NetHT - f.AvoirsHT);
            return (P: p, C: c, Bons: siens, Livre: livre, Facture: facture);
        })
        .Where(x => CalculsListes.CommandeNonSoldee(x.C.NetHT, x.Livre, x.Facture)
            && (x.C.PremiereValidation is not { } d || CalculsListes.Dans(DateOnly.FromDateTime(d), ctx.F.Du, ctx.F.Au)))
        .OrderBy(x => ctx.Nom(x.P.ClientId), StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.P.Code).ToList();

        // Commandes de vente directe (sans commercial : elles disparaissent quand on filtre par commercial).
        var ventes = (string.IsNullOrEmpty(ctx.F.Activite) || ctx.F.Activite == CatalogueEtats.VenteDirecte) && ctx.F.Commercial is null
            ? (await src.CommandesVenteAsync(ctx.F.Entite, ct)).Where(c => c.Etat != "annule" && (ctx.F.Client is not { } cl || c.ClientId == cl)
                && (ctx.F.Projet is not { } pr || c.ProjetId == pr) && CalculsListes.CommandeNonSoldee(c.TotalHT, c.LivreHT, c.FactureHT)
                && CalculsListes.Dans(c.Date, ctx.F.Du, ctx.F.Au)).ToList()
            : [];
        await Nommer(ctx, ventes.Select(v => v.ClientId), ct);

        IReadOnlyList<IndicateurEtat> indicateurs =
        [
            Nb("Projets", retenus.Count), Nb("Commandes de vente", ventes.Count),
            I("Commandé HT", T.Montant, retenus.Sum(x => x.C.NetHT) + ventes.Sum(v => v.TotalHT)),
            I("Reste à livrer HT", T.Montant, retenus.Sum(x => Math.Max(0, x.C.NetHT - x.Livre)) + ventes.Sum(v => Math.Max(0, v.TotalHT - v.LivreHT))),
            I("Reste à facturer HT", T.Montant, retenus.Sum(x => Math.Max(0, x.C.NetHT - x.Facture)) + ventes.Sum(v => Math.Max(0, v.TotalHT - v.FactureHT))),
        ];
        if (ctx.F.Detail)
        {
            // Détail : les dalles ou zones commandées qui ne sont sur aucun bon, valorisées au prix net de leur devis validé (comme un bon).
            var lignes = new List<LigneEtat>();
            foreach (var x in retenus)
            {
                var livrees = x.Bons.SelectMany(b => b.Dalles).ToHashSet();
                var restantes = x.P.Zones.Where(z => x.C.DallesCommandees.Contains(z.Id) && !livrees.Contains(z.Id)).ToList();
                if (restantes.Count == 0) continue;
                var valides = await src.DevisValidesAsync(x.P.Id, ct);
                foreach (var z in restantes)
                {
                    var d = valides.FirstOrDefault(v => v.PrixNet.ContainsKey(z.Id));
                    var prix = d?.PrixNet[z.Id] ?? 0;
                    var q = d?.Quantites?.GetValueOrDefault(z.Id);
                    var quantite = q?.Quantite ?? z.Surface;
                    lignes.Add(L(new Dictionary<string, object?>
                    {
                        ["client"] = ctx.Nom(x.P.ClientId), ["code"] = x.P.Code, ["libelle"] = x.P.Libelle, ["commercial"] = x.P.CommercialNom, ["entite"] = x.P.Entite,
                        ["article"] = z.Reference, ["produit"] = Designation(z.Emplacement, x.P), ["mesure"] = q?.Unite ?? M2, ["quantite"] = quantite,
                        ["prix"] = prix, ["ht"] = Math.Round(prix * quantite, 2),
                    }, LienProjet(x.P.Id), x.P.Entite));
                }
            }
            return (indicateurs,
            [
                new SectionEtat("Dalles et zones commandées non livrées",
                [
                    Col("client", "Client", T.Texte, 2.3), Col("code", "Projet", T.Texte, 1.4), Col("libelle", "Projet attaché", T.Texte, 1.9),
                    Col("commercial", "Commercial", T.Texte, 1.3), Col("entite", "Société", T.Entite, 0.75), Col("article", "N° Article", T.Texte, 1.55),
                    Col("produit", "Produits", T.Texte, 2), Col("mesure", "Mesure", T.Texte, 0.6), Col("quantite", "Quantité", T.Surface, 0.9, true),
                    Col("prix", "Prix net HT", T.Montant, 1.1), Col("ht", "Montant HT", T.Montant, 1.25, true),
                ], lignes, "Aucune dalle ni zone commandée en attente de livraison."),
            ]);
        }
        var lignesProjets = retenus.Select(x => L(new Dictionary<string, object?>
        {
            ["client"] = ctx.Nom(x.P.ClientId), ["code"] = x.P.Code, ["libelle"] = x.P.Libelle, ["commercial"] = x.P.CommercialNom, ["entite"] = x.P.Entite,
            ["date"] = x.C.PremiereValidation is { } d ? DateOnly.FromDateTime(d) : null, ["commande"] = x.C.NetHT, ["livre"] = x.Livre,
            ["resteLivrer"] = Math.Max(0, x.C.NetHT - x.Livre), ["facture"] = x.Facture, ["resteFacturer"] = Math.Max(0, x.C.NetHT - x.Facture),
        }, LienProjet(x.P.Id), x.P.Entite)).ToList();
        var lignesVentes = ventes.OrderBy(v => ctx.Nom(v.ClientId), StringComparer.CurrentCultureIgnoreCase).ThenBy(v => v.Numero).Select(v => L(new Dictionary<string, object?>
        {
            ["client"] = ctx.Nom(v.ClientId), ["code"] = v.Numero, ["libelle"] = Attache(ctx, v.ProjetId, null, SourcesPieces.Negoce), ["commercial"] = null,
            ["entite"] = v.Entite, ["date"] = v.Date, ["commande"] = v.TotalHT, ["livre"] = v.LivreHT, ["resteLivrer"] = Math.Max(0, v.TotalHT - v.LivreHT),
            ["facture"] = v.FactureHT, ["resteFacturer"] = Math.Max(0, v.TotalHT - v.FactureHT),
        }, LienProjet(v.ProjetId), v.Entite)).ToList();
        return (indicateurs,
        [
            new SectionEtat(null, ColonnesCommandes, lignesProjets, "Aucun projet commandé non soldé pour ces critères."),
            new SectionEtat("Ventes directes", ColonnesCommandes, lignesVentes, "Aucune commande de vente directe non soldée."),
        ]);
    }

    // ---------------------------------------------------------------- Liste des produits facturés

    private static readonly ColonneEtat[] ColonnesProduitsFactures =
    [
        Col("client", "Client", T.Texte, 2), Col("commercial", "Commercial", T.Texte, 1.3), Col("numero", "Facture n°", T.Texte, 1.45),
        Col("date", "Date", T.Date, 0.85), Col("projet", "Projet attaché", T.Texte, 1.6), Col("article", "N° Article", T.Texte, 1.55),
        Col("produit", "Produits", T.Texte, 1.7), Col("mesure", "Mesure", T.Texte, 0.6), Col("quantite", "Quantité", T.Surface, 0.9, true),
        Col("prix", "Prix unitaire HT", T.Montant, 1), Col("ht", "Montant HT", T.Montant, 1.2, true), Col("tva", "TVA %", T.Nombre, 0.6),
        Col("entite", "Société", T.Entite, 0.75),
    ];

    /// <summary>
    /// Lignes d'une facture filtrées par produit : la dalle ou la zone (référence et emplacement pris dans le projet), l'article d'une vente directe,
    /// ou la ligne sans produit (acompte). Le montant HT est celui de la ligne, avant déduction d'un acompte (décidé le 2026-12-20).
    /// </summary>
    private static IEnumerable<LigneEtat> LignesProduits(Ctx ctx, FactureSynthese f)
    {
        var p = ctx.Projet(f.ProjetId);
        var zones = p?.Zones.ToDictionary(z => z.Id) ?? new Dictionary<Guid, ZoneSynthese>();
        return f.Lignes.Select(l =>
        {
            if (l.Article is not null) return (Article: l.Article, Produit: l.Libelle, Famille: l.Famille, Mesure: l.Unite, Ligne: l);
            var z = l.DalleId is { } id ? zones.GetValueOrDefault(id) : null;
            var article = z?.Reference ?? (l.DalleId is null ? "" : l.Libelle.Split(" · ")[0]);
            var produit = l.DalleId is null ? l.Libelle : Designation(z?.Emplacement, p);
            return (Article: article, Produit: produit, Famille: (string?)null, Mesure: l.Quantite is null ? null : l.Unite ?? M2, Ligne: l);
        }).Where(x => ProduitRetenu(ctx, x.Article, x.Produit, x.Famille, x.Mesure)).Select(x => L(new Dictionary<string, object?>
        {
            ["client"] = NomClient(ctx, f.ClientId, f.ClientNom), ["commercial"] = CommercialDe(ctx, f.ProjetId), ["numero"] = f.Numero, ["date"] = f.Date,
            ["projet"] = Attache(ctx, f.ProjetId, f.ProjetCode, f.Source), ["article"] = x.Article, ["produit"] = x.Produit,
            ["mesure"] = x.Mesure, ["quantite"] = x.Ligne.Quantite, ["prix"] = x.Ligne.PrixUnitaire, ["ht"] = x.Ligne.MontantHT,
            ["tva"] = f.TauxTva, ["entite"] = f.Entite,
        }, LienProjet(f.ProjetId), f.Entite));
    }

    private async Task<Res> ProduitsFactures(Ctx ctx, CancellationToken ct)
    {
        // Une facture annulée (avoir total, ou annulation d'une vente directe) ne facture plus ses produits.
        var factures = (await Factures(ctx, ct)).Where(f => !f.Annulee).OrderBy(f => f.Date).ThenBy(f => f.Numero).ToList();
        var lignes = factures.SelectMany(f => LignesProduits(ctx, f)).ToList();
        return ([Nb("Lignes", lignes.Count), I("Surface facturée (m²)", T.Surface, lignes.Where(l => l.Valeurs["mesure"] as string == M2).Sum(l => Calculs.EnDecimal(l.Valeurs["quantite"]))),
                I("Montant HT", T.Montant, lignes.Sum(l => Calculs.EnDecimal(l.Valeurs["ht"])))],
            [new SectionEtat(null, ColonnesProduitsFactures, lignes, "Aucun produit facturé pour ces critères.")]);
    }

    // ---------------------------------------------------------------- Relevé clients

    private async Task<Res> Releve(Ctx ctx, CancellationToken ct)
    {
        var factures = (await src.FacturesAsync(ctx.F.Entite, ct)).Where(f => !f.Cession && ctx.Retenu(f.ClientId, f.ProjetId, f.Source)).ToList();
        var reglements = (await src.ReglementsDetailAsync(DateOnly.MinValue, ctx.F.Au ?? DateOnly.MaxValue, ctx.F.Entite, ct))
            .Where(r => !r.Cession && ctx.Retenu(r.ClientId, r.ProjetId, r.Source)).ToList();
        var mouvements = CalculsListes.Mouvements(factures, reglements, ctx.Jour).Where(m => ctx.F.Au is not { } au || m.Date <= au).ToList();
        await Nommer(ctx, mouvements.Select(m => m.ClientId), ct);
        var lignes = new List<LigneEtat>();
        var soldes = new List<decimal>();
        foreach (var g in mouvements.GroupBy(m => m.ClientId).OrderBy(g => ctx.Nom(g.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            var nom = ctx.Nom(g.Key);
            var avant = g.Where(m => ctx.F.Du is { } du && m.Date < du).ToList();
            var periode = g.Except(avant).ToList();
            var solde = avant.Sum(m => m.Debit - m.Credit);
            var siennes = new List<LigneEtat>();
            if (avant.Count > 0)
                siennes.Add(L(new Dictionary<string, object?>
                {
                    ["client"] = nom, ["date"] = ctx.F.Du, ["piece"] = "", ["libelle"] = "Solde antérieur", ["debit"] = solde > 0 ? solde : 0m,
                    ["credit"] = solde < 0 ? -solde : 0m, ["solde"] = solde,
                }));
            foreach (var m in periode)
            {
                solde += m.Debit - m.Credit;
                siennes.Add(L(new Dictionary<string, object?>
                {
                    ["client"] = nom, ["date"] = m.Date, ["piece"] = m.Piece, ["libelle"] = m.Libelle, ["projet"] = Attache(ctx, m.ProjetId, null, m.ProjetId is null ? SourcesPieces.Negoce : SourcesPieces.Projets),
                    ["entite"] = m.Entite, ["debit"] = m.Debit, ["credit"] = m.Credit, ["solde"] = solde,
                }, LienProjet(m.ProjetId), m.Entite));
            }
            // Montant solde >= : clients dont le solde final atteint le montant.
            if (ctx.F.Solde is { } min && solde < min) continue;
            lignes.AddRange(siennes);
            lignes.Add(new LigneEtat(new Dictionary<string, object?>
            {
                ["client"] = $"Total {nom}", ["debit"] = siennes.Sum(l => Calculs.EnDecimal(l.Valeurs["debit"])),
                ["credit"] = siennes.Sum(l => Calculs.EnDecimal(l.Valeurs["credit"])), ["solde"] = solde,
            }, LienFiche(g.Key), Genre: GenresLigne.SousTotal));
            soldes.Add(solde);
        }
        return ([Nb("Clients", soldes.Count), I("Total des soldes", T.Montant, soldes.Sum()), I("Soldes débiteurs", T.Montant, soldes.Where(s => s > 0).Sum()),
                I("Soldes créditeurs", T.Montant, soldes.Where(s => s < 0).Sum())],
        [
            new SectionEtat(null,
            [
                Col("client", "Client", T.Texte, 2.4), Col("date", "Date", T.Date, 0.85), Col("piece", "Pièce", T.Texte, 1.45), Col("libelle", "Libellé", T.Texte, 2.4),
                Col("projet", "Projet attaché", T.Texte, 1.9), Col("entite", "Société", T.Entite, 0.75), Col("debit", "Débit", T.Montant, 1.3, true),
                Col("credit", "Crédit", T.Montant, 1.3, true), Col("solde", "Solde", T.Montant, 1.3),
            ], lignes, "Aucun mouvement pour ces critères."),
        ]);
    }

    // ---------------------------------------------------------------- Produits et stock (négoce)

    /// <param name="genre">« tous » (liste des produits), « rupture » (choix : stock nul ou sous le seuil) ou « stock » (produits en stock).</param>
    private async Task<Res> ListeProduits(Ctx ctx, CancellationToken ct, string genre)
    {
        var tous = (await src.StockAsync(ctx.F.Entite, ct)).Where(s => ProduitRetenu(ctx, s.Code, s.Designation, s.Categorie, s.Unite)).ToList();
        var liste = genre switch
        {
            "rupture" => tous.Where(s => ctx.F.Choix == "sous_seuil" ? s.SousSeuil : CalculsListes.Rupture(s)).ToList(),
            "stock" => tous.Where(s => s.Quantite > 0).ToList(),
            _ => tous,
        };
        var colonnes = new List<ColonneEtat>
        {
            Col("article", "N° Article", T.Texte, 1.3), Col("produit", "Produits", T.Texte, 2.8), Col("famille", "Famille", T.Texte, 1.6),
            Col("mesure", "Mesure", T.Texte, 0.7), Col("entite", "Société", T.Entite, 0.8),
        };
        if (genre == "tous") colonnes.Add(Col("prixVente", "Prix de vente HT", T.Montant, 1.2));
        colonnes.AddRange([Col("quantite", "Stock", T.Nombre, 1), Col("seuil", "Seuil d'alerte", T.Nombre, 1), Col("cout", "Coût moyen", T.Montant, 1.1)]);
        if (genre != "rupture") colonnes.Add(Col("valeur", "Valeur du stock", T.Montant, 1.3, true));
        var lignes = liste.OrderBy(s => s.Categorie).ThenBy(s => s.Code).ThenBy(s => s.Entite).Select(s => L(new Dictionary<string, object?>
        {
            ["article"] = s.Code, ["produit"] = s.Designation, ["famille"] = s.Categorie, ["mesure"] = s.Unite, ["entite"] = s.Entite, ["prixVente"] = s.PrixVente,
            ["quantite"] = s.Quantite, ["seuil"] = s.Seuil, ["cout"] = s.CoutMoyen, ["valeur"] = s.Valeur,
        }, "/achats-stock/stock", s.Entite)).ToList();
        return (
        [
            Nb(genre == "rupture" ? "Produits en rupture" : "Produits", liste.Select(s => s.Code).Distinct().Count()), Nb("Lignes (article et société)", liste.Count),
            I("Valeur du stock", T.Montant, liste.Sum(s => s.Valeur)), Nb("Sous le seuil d'alerte", liste.Count(s => s.SousSeuil)),
        ], [new SectionEtat(null, colonnes, lignes, genre == "rupture" ? "Aucun produit en rupture." : "Aucun produit pour ces critères.")]);
    }

    private static readonly IReadOnlyDictionary<string, string> EtatsAchatListe = new Dictionary<string, string>
    {
        ["en_attente"] = "En attente", ["partielle"] = "Partiellement reçue", ["recue"] = "Reçue", ["annulee"] = "Annulée",
    };

    private async Task<Res> ProduitsCommandes(Ctx ctx, CancellationToken ct, bool nonSoldes)
    {
        var achats = (await src.AchatsAsync(ctx.F.Du ?? DateOnly.MinValue, ctx.F.Au ?? DateOnly.MaxValue, ctx.F.Entite, ct)).Where(a => a.Etat != "annulee").ToList();
        var lignes = achats.OrderBy(a => a.Date).ThenBy(a => a.Numero).SelectMany(a => (a.Lignes ?? [])
            .Where(l => (!nonSoldes || l.Reste > 0) && ProduitRetenu(ctx, l.Code, l.Designation, l.Famille, l.Unite))
            .Select(l => L(new Dictionary<string, object?>
            {
                ["date"] = a.Date, ["numero"] = a.Numero, ["fournisseur"] = a.Fournisseur, ["article"] = l.Code, ["produit"] = l.Designation, ["famille"] = l.Famille,
                ["mesure"] = l.Unite, ["quantite"] = l.Quantite, ["recue"] = l.QuantiteRecue, ["reste"] = l.Reste, ["prix"] = l.PrixUnitaire, ["ht"] = l.MontantHT,
                ["resteHt"] = Math.Round(l.Reste * l.PrixUnitaire, 2, MidpointRounding.AwayFromZero), ["etat"] = EtatsAchatListe.GetValueOrDefault(a.Etat, a.Etat),
                ["entite"] = a.Entite,
            }, "/achats-stock/commandes", a.Entite))).ToList();
        decimal S(string c) => lignes.Sum(l => Calculs.EnDecimal(l.Valeurs[c]));
        return ([Nb("Lignes", lignes.Count), Nb("Commandes", lignes.Select(l => l.Valeurs["numero"]).Distinct().Count()), I("Montant HT", T.Montant, S("ht")),
                I("Reste à recevoir HT", T.Montant, S("resteHt"), S("resteHt") > 0)],
        [
            new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 0.85), Col("numero", "Commande n°", T.Texte, 1.4), Col("fournisseur", "Fournisseur", T.Texte, 2),
                Col("article", "N° Article", T.Texte, 1.2), Col("produit", "Produits", T.Texte, 2.2), Col("famille", "Famille", T.Texte, 1.3),
                Col("mesure", "Mesure", T.Texte, 0.6), Col("quantite", "Commandé", T.Nombre, 0.9, true), Col("recue", "Reçu", T.Nombre, 0.9, true),
                Col("reste", "Reste", T.Nombre, 0.9, true), Col("prix", "Prix unitaire HT", T.Montant, 1), Col("ht", "Montant HT", T.Montant, 1.2, true),
                Col("resteHt", "Reste HT", T.Montant, 1.2, true), Col("etat", "État", T.Texte, 1.1), Col("entite", "Société", T.Entite, 0.75),
            ], lignes, nonSoldes ? "Aucun produit commandé en attente de réception." : "Aucun produit commandé pour ces critères."),
        ]);
    }

    private async Task<Res> MouvementsStock(Ctx ctx, CancellationToken ct, bool entrees)
    {
        var mouvements = (await src.MouvementsAsync(ctx.F.Du ?? DateOnly.MinValue, ctx.F.Au ?? DateOnly.MaxValue, ctx.F.Entite, ct))
            .Where(m => (entrees ? CalculsListes.EntreeStock(m) : CalculsListes.SortieHorsVente(m)) && ProduitRetenu(ctx, m.Code, m.Designation, m.Famille, m.Unite))
            .OrderBy(m => m.Date).ToList();
        static string Origine(MouvementSynthese m) => m.PieceType switch
        {
            "reception" => $"Réception {m.PieceNumero}".Trim(),
            "commande_usine" => $"Commande usine {m.PieceNumero}".Trim(),
            _ => m.Type == "production" ? "Production" : m.Motif ?? "Saisie",
        };
        var lignes = mouvements.Select(m => L(new Dictionary<string, object?>
        {
            ["date"] = m.Date, ["article"] = m.Code, ["produit"] = m.Designation, ["famille"] = m.Famille, ["mesure"] = m.Unite, ["quantite"] = Math.Abs(m.Quantite),
            ["cout"] = m.CoutUnitaire, ["valeur"] = Math.Round(Math.Abs(m.Quantite) * m.CoutUnitaire, 2, MidpointRounding.AwayFromZero), ["origine"] = Origine(m),
            ["par"] = m.Par, ["entite"] = m.Entite,
        }, "/achats-stock/stock", m.Entite)).ToList();
        decimal S(string c) => lignes.Sum(l => Calculs.EnDecimal(l.Valeurs[c]));
        return ([Nb(entrees ? "Entrées" : "Sorties", lignes.Count), I("Valeur", T.Montant, S("valeur"))],
        [
            new SectionEtat(null,
            [
                Col("date", "Date", T.Date, 0.85), Col("article", "N° Article", T.Texte, 1.2), Col("produit", "Produits", T.Texte, 2.3),
                Col("famille", "Famille", T.Texte, 1.3), Col("mesure", "Mesure", T.Texte, 0.6), Col("quantite", "Quantité", T.Nombre, 0.9, true),
                Col("cout", "Coût unitaire", T.Montant, 1), Col("valeur", "Valeur", T.Montant, 1.2, true), Col("origine", entrees ? "Origine" : "Motif ou pièce", T.Texte, 2),
                Col("par", "Saisi par", T.Texte, 1.2), Col("entite", "Société", T.Entite, 0.75),
            ], lignes, entrees ? "Aucune entrée en stock pour ces critères." : "Aucune sortie hors-ventes pour ces critères."),
        ]);
    }
}
