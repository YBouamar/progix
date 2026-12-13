using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>Origine de l'attribution d'une ligne de CA à un commercial (décision D2), dans l'ordre de priorité.</summary>
public static class OriginesAttribution
{
    public const string Affaire = "affaire", Projet = "projet", Titulaire = "titulaire", NonAffecte = "non_affecte";
}

/// <summary>Affaire liée à une pièce (projet, devis de vente ou commande de vente), avec ce qu'il faut pour attribuer le CA.</summary>
public sealed record AffaireAttribuable(Guid AffaireId, string Code, Guid CommercialId, string CommercialNom, Guid? PartenaireId, string Entite);

/// <summary>
/// Ce que l'attribution lit autour des lignes de CA : affaires liées par (type de lien, cible), devis et projet d'origine des commandes de vente,
/// commerciaux des projets, historique des titulaires par partenaire (toutes sociétés, la ligne choisit la sienne).
/// </summary>
public sealed record ContexteAttribution(
    IReadOnlyDictionary<(string Type, Guid Cible), AffaireAttribuable> Affaires,
    IReadOnlyDictionary<Guid, Guid> DevisDesCommandes,
    IReadOnlyDictionary<Guid, Guid> ProjetsDesCommandes,
    IReadOnlyDictionary<Guid, ProjetResume> Projets,
    IReadOnlyDictionary<Guid, IReadOnlyList<HistoriquePortefeuille>> Historiques)
{
    public static readonly ContexteAttribution Vide = new(
        new Dictionary<(string, Guid), AffaireAttribuable>(), new Dictionary<Guid, Guid>(), new Dictionary<Guid, Guid>(),
        new Dictionary<Guid, ProjetResume>(), new Dictionary<Guid, IReadOnlyList<HistoriquePortefeuille>>());
}

/// <summary>Ligne de CA (facture ou avoir) avec son commercial attribué ; commercial nul : « Non affecté ».</summary>
public sealed record LigneAttribuee(LigneChiffreAffaires Ligne, Guid? CommercialId, string? CommercialNom, string Origine, Guid? AffaireId)
{
    public int Decade => ChiffreAffaires.Decade(Ligne.Date);
    public decimal Montant => Ligne.MontantHT;
}

/// <summary>Total d'un commercial ; <c>CommercialId</c> nul : la ligne « Non affecté ».</summary>
public sealed record TotalCommercial(Guid? CommercialId, string Nom, decimal Montant);

/// <summary>Cellule du suivi réalisé et prévu. <c>AVenir</c> : décade pas encore commencée, non comparée.</summary>
public sealed record CelluleSuivi(decimal Reel, decimal Prevu, bool AVenir)
{
    /// <summary>Écart en % (réalisé ÷ prévu − 1), nul sans prévu ou pour une décade à venir.</summary>
    public decimal? Ecart => Prevu == 0 || AVenir ? null : Math.Round((Reel / Prevu - 1) * 100, 1);
}

public sealed record ReelRegion(Guid? RegionId, int Mois, int Decade, decimal Montant);
public sealed record PrevuRegion(Guid RegionId, int Mois, int Decade, decimal Montant);

/// <summary>Ligne du suivi : trois décades du mois, cumul du mois, cumul de l'année (jusqu'au mois inclus). <c>RegionId</c> nul : « Sans région » ou total.</summary>
public sealed record LigneSuivi(Guid? RegionId, string Nom, IReadOnlyList<CelluleSuivi> Cellules, bool Total = false);

/// <summary>Ligne lue d'un fichier de CA historique : client (code ou nom), année, montant HT ; ou l'erreur qui l'écarte.</summary>
public sealed record LigneHistoriqueLue(int Numero, string? Code, string? Nom, int? Annee, decimal? Montant, string? Erreur);

/// <summary>
/// CA commercial HT (lot 9a, décisions D1 et D2) : lignes de <see cref="IChiffreAffairesClients"/> des deux sources (post-tension et autres activités,
/// ventes directes), en net HT, avoir à sa date, cessions déjà exclues par les contrats (D18), puis attribuées à un commercial :
/// commercial de l'affaire liée, sinon du projet, sinon titulaire du client chez la société à la date de la pièce
/// (<see cref="Portefeuille.TitulaireA"/>), sinon « Non affecté », pour que la somme par commercial retombe sur le total.
/// Contient aussi le suivi réalisé et prévu par région et décade, et la lecture d'un fichier de CA historique (D9).
/// Construit à la demande par les points d'accès (le module est gelé).
/// </summary>
public class ChiffreAffaires(CommercialDbContext db, IEnumerable<IChiffreAffairesClients> sources, IProjetsLookup projets, ICarnetVentes ventes)
{
    public const string LibelleNonAffecte = "Non affecté";
    public const string LibelleSansRegion = "Sans région";
    public const string ActiviteVenteDirecte = "vente_directe";

    /// <summary>Décade d'une date : 1 (jours 1 à 10), 2 (11 à 20), 3 (21 à la fin du mois).</summary>
    public static int Decade(DateOnly d) => d.Day <= 10 ? 1 : d.Day <= 20 ? 2 : 3;

    /// <summary>Premier jour d'une décade.</summary>
    public static DateOnly DebutDecade(int annee, int mois, int decade) => new(annee, mois, decade switch { 1 => 1, 2 => 11, _ => 21 });

    /// <summary>
    /// Commercial d'une ligne (D2). Une affaire ne compte que si elle est de la société de la pièce et du même client (un projet dont le client a
    /// changé n'attribue plus par son affaire). Ordre : affaire liée au projet, à la commande de vente, au devis de vente d'origine de la commande ;
    /// puis commercial du projet (celui de la pièce, sinon celui de la commande) ; puis titulaire du client chez la société à la date de la pièce.
    /// </summary>
    public static LigneAttribuee Attribuer(LigneChiffreAffaires l, ContexteAttribution c)
    {
        AffaireAttribuable? Affaire(string type, Guid? cible) =>
            cible is { } id && c.Affaires.TryGetValue((type, id), out var a) && a.Entite == l.Entite && a.PartenaireId == l.ClientId ? a : null;

        var devis = l.CommandeVenteId is { } cmd && c.DevisDesCommandes.TryGetValue(cmd, out var d) ? d : (Guid?)null;
        var affaire = Affaire(TypesPiece.Projet, l.ProjetId) ?? Affaire(TypesPiece.CommandeVente, l.CommandeVenteId) ?? Affaire(TypesPiece.DevisVente, devis);
        if (affaire is not null) return new LigneAttribuee(l, affaire.CommercialId, affaire.CommercialNom, OriginesAttribution.Affaire, affaire.AffaireId);

        var projetId = l.ProjetId ?? (l.CommandeVenteId is { } c2 && c.ProjetsDesCommandes.TryGetValue(c2, out var p) ? p : (Guid?)null);
        if (projetId is { } pid && c.Projets.TryGetValue(pid, out var projet) && projet.CommercialId is { } commercialProjet)
            return new LigneAttribuee(l, commercialProjet, projet.CommercialNom, OriginesAttribution.Projet, null);

        if (c.Historiques.TryGetValue(l.ClientId, out var lignes) && Portefeuille.TitulaireA(lignes.Where(h => h.Entite == l.Entite), l.Date) is { } titulaire)
            return new LigneAttribuee(l, titulaire.CommercialId, titulaire.CommercialNom, OriginesAttribution.Titulaire, null);

        return new LigneAttribuee(l, null, null, OriginesAttribution.NonAffecte, null);
    }

    /// <summary>
    /// Total par commercial, la ligne « Non affecté » en dernier : la somme des totaux égale toujours le total des lignes.
    /// <paramref name="noms"/> donne le nom à afficher (équipe), sinon le nom porté par la pièce.
    /// </summary>
    public static IReadOnlyList<TotalCommercial> ParCommercial(IEnumerable<LigneAttribuee> lignes, IReadOnlyDictionary<Guid, string>? noms = null) =>
        lignes.GroupBy(l => l.CommercialId)
            .Select(g => new TotalCommercial(g.Key,
                g.Key is { } id ? noms?.GetValueOrDefault(id) ?? g.Select(x => x.CommercialNom).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "" : LibelleNonAffecte,
                g.Sum(x => x.Montant)))
            .OrderBy(t => t.CommercialId is null).ThenByDescending(t => t.Montant).ThenBy(t => t.Nom).ToList();

    /// <summary>Lignes visibles : un technico-commercial (limité à son portefeuille) ne voit que le CA qui lui est attribué ; société imposée respectée.</summary>
    public static IEnumerable<LigneAttribuee> Visibles(IEnumerable<LigneAttribuee> lignes, ClaimsPrincipal u)
    {
        var e = u.EntiteImposee();
        var moi = Perimetre.LimiteAuPortefeuille(u) ? u.UserId() : (Guid?)null;
        return lignes.Where(l => (e is null || l.Ligne.Entite == e) && (moi is null || l.CommercialId == moi));
    }

    /// <summary>Lignes de CA de la période (dates incluses), des deux sources, attribuées. <paramref name="entite"/> nulle : les deux sociétés.</summary>
    public async Task<IReadOnlyList<LigneAttribuee>> LireAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var lignes = new List<LigneChiffreAffaires>();
        foreach (var s in sources) lignes.AddRange(await s.LignesAsync(du, au, entite, ct));
        if (lignes.Count == 0) return [];
        var contexte = await ContexteAsync(lignes, ct);
        return lignes.OrderBy(l => l.Date).ThenBy(l => l.Numero).Select(l => Attribuer(l, contexte)).ToList();
    }

    /// <summary>Lit en une fois les liens d'affaires, commandes de vente, projets et historiques des titulaires utiles aux lignes.</summary>
    private async Task<ContexteAttribution> ContexteAsync(IReadOnlyList<LigneChiffreAffaires> lignes, CancellationToken ct)
    {
        var projetIds = lignes.Where(l => l.ProjetId is not null).Select(l => l.ProjetId!.Value).ToHashSet();
        var commandeIds = lignes.Where(l => l.CommandeVenteId is not null).Select(l => l.CommandeVenteId!.Value).Distinct().ToList();
        var devisDesCommandes = new Dictionary<Guid, Guid>();
        var projetsDesCommandes = new Dictionary<Guid, Guid>();
        if (commandeIds.Count > 0)
            foreach (var cmd in await ventes.CommandesAsync(commandeIds, null, null, ct))
            {
                if (cmd.DevisId is { } dv) devisDesCommandes[cmd.Id] = dv;
                if (cmd.ProjetId is { } pj) { projetsDesCommandes[cmd.Id] = pj; projetIds.Add(pj); }
            }

        var cibles = projetIds.Concat(commandeIds).Concat(devisDesCommandes.Values).Distinct().ToList();
        var liens = await db.Liens.AsNoTracking().Where(x => cibles.Contains(x.CibleId))
            .Join(db.Affaires.AsNoTracking(), x => x.AffaireId, a => a.Id, (x, a) => new { x.Type, x.CibleId, a.Id, a.Code, a.CommercialId, a.CommercialNom, a.Entite, a.FicheId })
            .Join(db.Fiches.AsNoTracking(), x => x.FicheId, f => f.Id, (x, f) => new { x.Type, x.CibleId, x.Id, x.Code, x.CommercialId, x.CommercialNom, x.Entite, f.PartenaireId })
            .ToListAsync(ct);
        var affaires = new Dictionary<(string, Guid), AffaireAttribuable>();
        foreach (var x in liens) affaires[(x.Type, x.CibleId)] = new AffaireAttribuable(x.Id, x.Code, x.CommercialId, x.CommercialNom, x.PartenaireId, x.Entite);

        var resumes = projetIds.Count > 0 ? await projets.ProjetsAsync(projetIds, ct) : new Dictionary<Guid, ProjetResume>();

        var clients = lignes.Select(l => l.ClientId).Distinct().ToList();
        var historiques = await db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null && clients.Contains(f.PartenaireId.Value))
            .Join(db.Portefeuille.AsNoTracking(), f => f.Id, h => h.FicheId, (f, h) => new { Partenaire = f.PartenaireId!.Value, h })
            .ToListAsync(ct);
        var parClient = historiques.GroupBy(x => x.Partenaire)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<HistoriquePortefeuille>)g.Select(x => x.h).ToList());

        return new ContexteAttribution(affaires, devisDesCommandes, projetsDesCommandes, resumes, parClient);
    }

    // ---------- Suivi réalisé et prévu par région et décade (repris d'Accroch')

    /// <summary>Vrai si la décade a commencé à la date donnée.</summary>
    public static bool Commencee(int annee, int mois, int decade, DateOnly aujourdhui) => DebutDecade(annee, mois, decade) <= aujourdhui;

    /// <summary>
    /// Suivi du mois et cumul de l'année jusqu'au mois inclus, par région puis « Sans région » (affichée seulement si elle a du réalisé dans l'année),
    /// et ligne de total. Les décades pas encore commencées ne sont pas comparées et leur prévu n'entre pas dans les cumuls (règle d'Accroch').
    /// </summary>
    public static IReadOnlyList<LigneSuivi> Suivi(int annee, int mois, IReadOnlyList<(Guid Id, string Nom)> regions, IReadOnlyCollection<ReelRegion> reels,
        IReadOnlyCollection<PrevuRegion> prevus, DateOnly aujourdhui)
    {
        var lignes = new List<LigneSuivi>();
        var cles = regions.Select(r => ((Guid?)r.Id, r.Nom)).Append(((Guid?)null, LibelleSansRegion));
        foreach (var (id, nom) in cles)
        {
            var decades = Enumerable.Range(1, 3).Select(d => new CelluleSuivi(
                reels.Where(r => r.RegionId == id && r.Mois == mois && r.Decade == d).Sum(r => r.Montant),
                id is null ? 0 : prevus.Where(p => p.RegionId == id && p.Mois == mois && p.Decade == d).Sum(p => p.Montant),
                !Commencee(annee, mois, d, aujourdhui))).ToList();
            var cumulMois = new CelluleSuivi(decades.Sum(c => c.Reel), decades.Where(c => !c.AVenir).Sum(c => c.Prevu), false);
            var cumulAnnee = new CelluleSuivi(
                reels.Where(r => r.RegionId == id && r.Mois <= mois).Sum(r => r.Montant),
                id is null ? 0 : prevus.Where(p => p.RegionId == id && p.Mois <= mois && Commencee(annee, p.Mois, p.Decade, aujourdhui)).Sum(p => p.Montant),
                false);
            if (id is null && cumulAnnee.Reel == 0) continue;
            lignes.Add(new LigneSuivi(id, nom, [.. decades, cumulMois, cumulAnnee]));
        }
        var total = Enumerable.Range(0, 5).Select(i => new CelluleSuivi(
            lignes.Sum(l => l.Cellules[i].Reel), lignes.Sum(l => l.Cellules[i].Prevu), i < 3 && !Commencee(annee, mois, i + 1, aujourdhui))).ToList();
        lignes.Add(new LigneSuivi(null, "Total", total, true));
        return lignes;
    }

    // ---------- Lecture d'un fichier de CA historique (décision D9)

    /// <summary>Erreur de lecture du fichier, message prêt à afficher.</summary>
    public sealed class ErreurImportCa(string message) : Exception(message);

    /// <summary>Montant lu dans une cellule : « 1 234 567,89 », « 1234567.89 », « 1.234.567,89 DH » ; vide : nul ; illisible : exception.</summary>
    public static decimal? LireMontant(string? brut)
    {
        var s = new string((brut ?? "").Where(c => !char.IsWhiteSpace(c) && c != ' ' && c != ' ').ToArray());
        foreach (var suffixe in new[] { "DH", "dh", "Dh", "MAD", "mad" }) if (s.EndsWith(suffixe, StringComparison.Ordinal)) s = s[..^suffixe.Length];
        if (s.Length == 0) return null;
        var virgule = s.LastIndexOf(',');
        var point = s.LastIndexOf('.');
        if (virgule >= 0 && point >= 0) s = virgule > point ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        else if (virgule >= 0) s = s.Replace(',', '.');
        else if (s.Count(c => c == '.') > 1) s = s.Replace(".", "");
        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)
            ? v : throw new FormatException(brut);
    }

    private static readonly string[] EntetesCode = ["code", "code client", "code tiers", "compte", "compte client"];
    private static readonly string[] EntetesNom = ["client", "raison sociale", "intitule", "intitule client", "societe", "nom", "nom client", "tiers"];
    private static readonly string[] EntetesAnnee = ["annee", "exercice", "an"];
    private static readonly string[] EntetesMontant = ["montant", "montant ht", "ca", "ca ht", "chiffre d affaires", "chiffre d affaires ht", "ca annuel", "ca annuel ht"];

    /// <summary>Année d'une colonne « CA 2023 », « 2023 », « CA HT 2023 » ; null sinon.</summary>
    public static int? AnneeDeColonne(string entete)
    {
        var mots = ImportProspects.Normaliser(entete).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => m is not ("ca" or "ht" or "chiffre" or "d" or "affaires")).ToList();
        return mots.Count == 1 && mots[0].Length == 4 && int.TryParse(mots[0], out var a) && a is >= 1990 and <= 2100 ? a : null;
    }

    /// <summary>
    /// Lignes d'un fichier de CA historique, deux présentations acceptées : une ligne par client et par année (colonnes « Année » et « Montant »),
    /// ou une ligne par client avec une colonne par année (« CA 2023 », « CA 2024 »..., comme l'export du CA par client). Le client se donne par
    /// son code client de la société ou par son nom. Une ligne d'en-tête est la première qui porte une colonne de client et des montants.
    /// Une cellule de montant vide ou nulle est ignorée ; un montant illisible ou négatif, une année hors bornes sont des erreurs de ligne.
    /// </summary>
    public static IReadOnlyList<LigneHistoriqueLue> LireHistorique(IReadOnlyList<string[]> tableau, int anneeMax)
    {
        for (var i = 0; i < tableau.Count; i++)
        {
            var entete = tableau[i].Select(ImportProspects.Normaliser).ToArray();
            int Col(string[] noms) => Array.FindIndex(entete, h => noms.Contains(h));
            var cCode = Col(EntetesCode);
            var cNom = Col(EntetesNom);
            if (cCode < 0 && cNom < 0) continue;
            var cAnnee = Col(EntetesAnnee);
            var cMontant = Col(EntetesMontant);
            var annees = tableau[i].Select((h, c) => (c, a: AnneeDeColonne(h))).Where(x => x.a is not null).ToList();
            if (annees.Count == 0 && (cAnnee < 0 || cMontant < 0)) continue;

            var resultat = new List<LigneHistoriqueLue>();
            for (var r = i + 1; r < tableau.Count; r++)
            {
                string? Cell(int c) => c >= 0 && c < tableau[r].Length && !string.IsNullOrWhiteSpace(tableau[r][c]) ? tableau[r][c].Trim() : null;
                var code = Cell(cCode);
                var nom = Cell(cNom);
                if (code is null && nom is null) continue;
                var cellules = annees.Count > 0
                    ? annees.Select(x => (Annee: (int?)x.a, Texte: Cell(x.c), TexteAnnee: (string?)null)).ToList()
                    : [(Annee: (int?)null, Texte: Cell(cMontant), TexteAnnee: Cell(cAnnee))];
                foreach (var (anneeColonne, texte, texteAnnee) in cellules)
                {
                    decimal? montant;
                    try { montant = LireMontant(texte); }
                    catch (FormatException) { resultat.Add(new LigneHistoriqueLue(r + 1, code, nom, anneeColonne, null, $"Montant illisible : « {texte} ».")); continue; }
                    if (montant is null or 0) continue;
                    var annee = anneeColonne ?? (int.TryParse((texteAnnee ?? "").Split('.')[0], out var a) ? a : null);
                    string? erreur = null;
                    if (annee is null) erreur = $"Année illisible : « {texteAnnee} ».";
                    else if (annee < 1990 || annee > anneeMax) erreur = $"Année {annee} hors bornes (1990 à {anneeMax}).";
                    else if (montant < 0) erreur = "Montant négatif.";
                    resultat.Add(new LigneHistoriqueLue(r + 1, code, nom, annee, montant, erreur));
                }
            }
            return resultat;
        }
        throw new ErreurImportCa("En-tête introuvable : il faut une colonne « Code client » ou « Client », et soit « Année » et « Montant », soit une colonne par année (« CA 2024 »).");
    }

    /// <summary>Trame Excel du CA historique : une ligne par client, une colonne par année.</summary>
    public static byte[] TrameHistorique(int anneeMax)
    {
        using var wb = new ClosedXML.Excel.XLWorkbook();
        var ws = wb.AddWorksheet("CA historique");
        string[] entetes = ["Code client", "Client", .. Enumerable.Range(anneeMax - 4, 5).Select(a => $"CA {a}")];
        for (var c = 0; c < entetes.Length; c++) ws.Cell(1, c + 1).Value = entetes[c];
        ws.Row(1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = "C0001";
        ws.Cell(2, 2).Value = "Exemple SARL";
        ws.Cell(2, 3).Value = 1250000;
        ws.Columns().AdjustToContents();
        using var flux = new MemoryStream();
        wb.SaveAs(flux);
        return flux.ToArray();
    }
}
