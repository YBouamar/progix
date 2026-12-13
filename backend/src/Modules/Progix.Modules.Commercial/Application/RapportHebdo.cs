using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Endpoints;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>Chiffres d'un commercial suivi pour l'année : mêmes champs et mêmes formules que <c>GET /api/commercial/objectifs</c> (lot 9a).</summary>
public sealed record StatCommercialSuivi(Guid CommercialId, string Nom, string? Initiales, decimal Objectif, decimal Attendu, decimal Realise, decimal Realisation,
    int Gagnees, int Ratees, int Cloturees, decimal Conversion, int EnCours, int ProspectsConvertis, decimal CaMois)
{
    public decimal Ecart => Realise - Attendu;
}

/// <summary>
/// Suivi de l'équipe pour l'année : commerciaux suivis, lignes de CA visibles de l'année (attribuées par <see cref="ChiffreAffaires"/>), affaires
/// des commerciaux suivis. Totaux de l'équipe et « hors équipe » calculés comme <c>/objectifs</c> : réalisé de l'équipe + hors équipe = total.
/// </summary>
public sealed record SuiviEquipe(int Annee, decimal Prorata, bool Limite, IReadOnlyList<StatCommercialSuivi> Commerciaux, IReadOnlyList<LigneAttribuee> Lignes)
{
    public decimal Objectif => Commerciaux.Sum(x => x.Objectif);
    public decimal Attendu => Commerciaux.Sum(x => x.Attendu);
    public decimal Realise => Commerciaux.Sum(x => x.Realise);
    public decimal Realisation => Statistiques.Realisation(Realise, Attendu);
    public int Gagnees => Commerciaux.Sum(x => x.Gagnees);
    public int Cloturees => Commerciaux.Sum(x => x.Cloturees);
    public decimal Conversion => Statistiques.Pourcentage(Gagnees, Cloturees);
    public decimal CaMois => Commerciaux.Sum(x => x.CaMois);
    public decimal Total => Lignes.Sum(l => l.Montant);
    public decimal HorsEquipe => Limite ? 0 : Total - Realise;
    public decimal NonAffecte => Limite ? 0 : Lignes.Where(l => l.CommercialId is null).Sum(l => l.Montant);
}

/// <summary>Carnet lu comme <c>GET /api/commercial/carnet</c> (lot 10) : lignes du périmètre et CA des trois derniers mois complets.</summary>
public sealed record CarnetLu(IReadOnlyList<LigneCarnet> Lignes, DateOnly Du, DateOnly Au, IReadOnlyList<LigneAttribuee> CaTroisMois)
{
    public decimal Commande => Lignes.Sum(l => l.Valeur.Commande);
    public decimal Livre => Lignes.Sum(l => l.Valeur.Livre);
    public decimal Reste => Lignes.Sum(l => l.Valeur.Reste);
    public decimal MontantTroisMois => CaTroisMois.Sum(l => l.Montant);
    public decimal? Visibilite => Carnet.Visibilite(Reste, MontantTroisMois);
    public IEnumerable<LigneCarnet> EstimesARelier => Lignes.Where(l => l.Valeur.Origine == OriginesCarnet.Estime);
}

/// <summary>Ligne de la balance du jour visible par la personne, avec son titulaire chez la société et son plafond.</summary>
public sealed record LigneBalanceVue(LigneBalance Ligne, Guid? CommercialId, string? CommercialNom, decimal? Plafond)
{
    public bool DepassePlafond => BalanceAgee.DepassePlafond(Ligne.Solde.Total, Plafond);
}

/// <summary>Balance du jour lue comme <c>GET /api/commercial/recouvrement</c> (lot 10) : lignes visibles et retours non régularisés de ces lignes.</summary>
public sealed record BalanceLue(DateOnly Au, IReadOnlyList<LigneBalanceVue> Lignes, IReadOnlyList<RetourImpaye> RetoursEnCours)
{
    public SoldeBalance Total => SoldeBalance.Somme(Lignes.Select(l => l.Ligne.Solde));
    public decimal Recouvre7j => Lignes.Sum(l => l.Ligne.Recouvre7j);
    public decimal EffetsRecus7j => Lignes.Sum(l => l.Ligne.EffetsRecus7j);
    public decimal ImpayesEnCours => RetoursEnCours.Sum(r => r.Montant);
    public int PlafondsDepasses => Lignes.Count(l => l.DepassePlafond);
}

/// <summary>Ligne du bloc « Chiffre d'affaires » du rapport. <c>CommercialId</c> nul : « Autres et non affecté ».</summary>
public sealed record LigneRapportCa(Guid? CommercialId, string Nom, decimal CaMois, decimal CumulAnnee, decimal ObjectifADate, decimal Realisation, int NombreClients,
    decimal ObjectifAnnuel);

/// <summary>Ligne du bloc « Affaires » du rapport : prospectées et accrochées dans l'année, carnet (reste à livrer HT) et carnet en mois de CA.</summary>
public sealed record LigneRapportAffaires(Guid? CommercialId, string Nom, int Prospectees, int Accrochees, decimal Transformation, decimal Carnet, decimal? CarnetEnMois);

/// <summary>Ligne du bloc « Recouvrement » du rapport (balance du jour, par titulaire chez la société).</summary>
public sealed record LigneRapportRecouvrement(Guid? CommercialId, string Nom, decimal Plus40, decimal Plus60, decimal Impayes, decimal RecouvreSemaine, decimal Total);

/// <summary>Ligne de l'onglet « Affaires en cours ».</summary>
public sealed record AffaireEnCoursRapport(string Commercial, string Code, string Societe, string Client, string Projet, string? Ville, decimal? CaEstime, string Statut,
    string? ProchaineAction, DateOnly? PrevueLe);

/// <summary>Contenu du rapport hebdomadaire, avant sa mise en Excel.</summary>
public sealed record ModeleRapport(int Annee, int Mois, int Semaine, DateOnly Au, string? Entite, IReadOnlyList<LigneRapportCa> Ca,
    IReadOnlyList<LigneRapportAffaires> Affaires, IReadOnlyList<LigneRapportRecouvrement> Recouvrement, IReadOnlyList<AffaireEnCoursRapport> EnCours)
{
    public string Titre => $"Rapport S{Semaine:00}-{Annee}";
    public string NomFichier => $"Rapport-S{Semaine:00}-{Annee}.xlsx";
}

/// <summary>
/// Lecture partagée du tableau de bord commercial et du rapport hebdomadaire (lot 9b). Aucun calcul propre : le CA vient de
/// <see cref="ChiffreAffaires"/> et les formules de <see cref="Statistiques"/> (lot 9a), le carnet de <see cref="Carnet"/> et la balance de
/// <see cref="BalanceAgee"/> (lot 10), lus avec les mêmes filtres de périmètre et de société que leurs points d'accès, pour des chiffres égaux
/// (vérifiés par les tests d'intégration). Construit par les points d'accès avec les services enregistrés (le module est gelé).
/// <para>Rapport repris d'Accroch' (« Rapport global ») : onglet « Rapport global » à trois blocs (chiffre d'affaires, affaires, recouvrement)
/// par commercial suivi, plus une ligne « Autres et non affecté » pour que chaque total égale celui de son écran ; onglet « Affaires en cours ».</para>
/// </summary>
public class RapportHebdo(CommercialDbContext db, ChiffreAffaires ca, Carnet carnet, BalanceAgee balance, Perimetre perimetre, IUtilisateursLookup utilisateurs)
{
    public const string LibelleAutres = "Autres et non affecté";
    public const string LibelleSansCommercial = "Sans commercial ou hors équipe";

    /// <summary>Semaine ISO d'une date (Accroch' : « Rapport S50-2026 »).</summary>
    public static int Semaine(DateOnly d) => ISOWeek.GetWeekOfYear(d.ToDateTime(TimeOnly.MinValue));

    /// <summary>Lignes de CA visibles d'une année (technico-commercial : son CA attribué ; compte limité : sa société).</summary>
    public async Task<IReadOnlyList<LigneAttribuee>> LignesAnneeAsync(int annee, string? entite, ClaimsPrincipal user, CancellationToken ct = default) =>
        ChiffreAffaires.Visibles(await ca.LireAsync(new DateOnly(annee, 1, 1), new DateOnly(annee, 12, 31), entite, ct), user).ToList();

    /// <summary>
    /// Suivi de l'équipe, mêmes règles que <c>/objectifs</c> : commerciaux suivis = équipe « présente dans les statistiques » (personnes actives de
    /// qualité commercial tant qu'elle est vide) plus toute personne ayant un objectif ; une personne limitée à l'autre société n'est pas suivie
    /// pour celle-ci ; le technico-commercial ne voit que lui. Formules de <see cref="Statistiques"/>.
    /// </summary>
    public async Task<SuiviEquipe> SuiviAsync(int a, string? e, IReadOnlyList<LigneAttribuee> lignes, ClaimsPrincipal user, DateTime maintenant, CancellationToken ct = default)
    {
        var limite = Perimetre.LimiteAuPortefeuille(user);
        var moi = user.UserId();
        var objectifs = await db.Objectifs.AsNoTracking().Where(o => o.Annee == a && (e == null || o.Entite == e)).ToListAsync(ct);
        var equipe = await db.Equipe.AsNoTracking().ToListAsync(ct);
        var commerciaux = await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial, ct);

        List<Guid> ids;
        if (limite) ids = [moi];
        else
        {
            var base_ = equipe.Count > 0 ? equipe.Where(m => m.DansStatistiques).Select(m => m.UserId) : commerciaux.Select(c => c.Id);
            ids = base_.Concat(objectifs.Select(o => o.CommercialId)).Distinct().ToList();
            if (e is not null)
            {
                var imposees = await utilisateurs.EntitesImposeesAsync(ids, ct);
                ids = ids.Where(id => imposees.GetValueOrDefault(id) is not { } x || x == e || objectifs.Any(o => o.CommercialId == id)).ToList();
            }
        }
        string NomDe(Guid id) => equipe.FirstOrDefault(m => m.UserId == id)?.Nom ?? commerciaux.FirstOrDefault(c => c.Id == id)?.Nom
            ?? lignes.FirstOrDefault(l => l.CommercialId == id && !string.IsNullOrWhiteSpace(l.CommercialNom))?.CommercialNom
            ?? (id == moi ? user.UserName() : "Commercial");

        var affaires = await db.Affaires.AsNoTracking().Where(x => (e == null || x.Entite == e) && ids.Contains(x.CommercialId))
            .Select(x => new AffaireStat(x.CommercialId, x.Statut, x.CreatedAt, x.DebutEtude, x.DateOffre, x.DateCloture, x.MotifPerte)).ToListAsync(ct);
        var debutAnnee = new DateTime(a, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var convertis = await db.Fiches.AsNoTracking().Where(f => f.DevenuClientLe >= debutAnnee && f.DevenuClientLe < debutAnnee.AddYears(1))
            .Join(db.Conditions.AsNoTracking().Where(c => c.CommercialId != null && (e == null || c.Entite == e)), f => f.Id, c => c.FicheId,
                (f, c) => new { f.Id, Commercial = c.CommercialId!.Value })
            .Distinct().ToListAsync(ct);

        var prorata = Statistiques.Prorata(a, maintenant);
        var moisCourant = a == maintenant.Year ? maintenant.Month : a < maintenant.Year ? 12 : 0;
        var stats = ids.Select(id =>
        {
            var objectif = objectifs.Where(o => o.CommercialId == id).Sum(o => o.Montant);
            var siens = lignes.Where(l => l.CommercialId == id).ToList();
            var realise = siens.Sum(l => l.Montant);
            var attendu = Statistiques.Attendu(objectif, prorata);
            var leurs = affaires.Where(x => x.CommercialId == id).ToList();
            var conversion = Statistiques.ConversionDe(leurs, a);
            return new StatCommercialSuivi(id, NomDe(id), equipe.FirstOrDefault(m => m.UserId == id)?.Initiales, objectif, attendu, realise,
                Statistiques.Realisation(realise, attendu), conversion.Gagnees, conversion.Ratees, conversion.Cloturees, conversion.Taux,
                Statistiques.EnCours(leurs), convertis.Count(c => c.Commercial == id), siens.Where(l => l.Ligne.Date.Month == moisCourant).Sum(l => l.Montant));
        }).OrderBy(x => x.Nom).ToList();
        return new SuiviEquipe(a, prorata, limite, stats, lignes);
    }

    /// <summary>Carnet du périmètre, comme <c>/carnet</c> sans filtre de commercial : affaires accrochées, CA des trois derniers mois complets.</summary>
    public async Task<CarnetLu> CarnetAsync(string? e, ClaimsPrincipal user, DateOnly aujourdhui, CancellationToken ct = default)
    {
        var q = AffairesEndpoints.AffairesDuCarnet(db, perimetre, user).AsNoTracking().Where(a => a.Statut == StatutsAffaire.Accrochee);
        if (e is not null) q = q.Where(a => a.Entite == e);
        var lignes = await carnet.LireAsync(await q.ToListAsync(ct), ct);
        var (du, au) = Carnet.TroisDerniersMois(aujourdhui);
        var caTrois = ChiffreAffaires.Visibles(await ca.LireAsync(du, au, e, ct), user).ToList();
        return new CarnetLu(lignes, du, au, caTrois);
    }

    /// <summary>Balance du jour, comme <c>/recouvrement</c> sans filtre : société imposée respectée, technico-commercial titulaire du client.</summary>
    public async Task<BalanceLue> BalanceAsync(string? e, ClaimsPrincipal user, DateOnly aujourdhui, CancellationToken ct = default)
    {
        var jour = await balance.LireAsync(e, aujourdhui, ct);
        var conditions = await balance.ConditionsAsync(jour.Lignes.Select(l => l.PartenaireId), ct);
        var noms = await ChiffreAffairesEndpoints.NomsEquipeAsync(db);
        var lignes = jour.Lignes
            .Select(l => (l, c: conditions.GetValueOrDefault((l.PartenaireId, l.Entite))))
            .Where(x => RecouvrementEndpoints.Voit(user, x.l.Entite, x.c))
            .Select(x => new LigneBalanceVue(x.l, x.c?.CommercialId, x.c?.CommercialId is { } id ? noms.GetValueOrDefault(id) ?? x.c.CommercialNom : null, x.c?.Plafond))
            .ToList();
        var retours = jour.Retours.Where(r => !r.Regularise && lignes.Any(x => x.Ligne.PartenaireId == r.ClientId && x.Ligne.Entite == r.Entite)).ToList();
        return new BalanceLue(aujourdhui, lignes, retours);
    }

    // ---------- Rapport hebdomadaire

    /// <summary>Lit tout ce que le rapport présente et le construit.</summary>
    public async Task<ModeleRapport> LireRapportAsync(string? e, ClaimsPrincipal user, DateTime maintenant, CancellationToken ct = default)
    {
        var aujourdhui = DateOnly.FromDateTime(maintenant);
        var annee = aujourdhui.Year;
        var lignes = await LignesAnneeAsync(annee, e, user, ct);
        var suivi = await SuiviAsync(annee, e, lignes, user, maintenant, ct);
        var lu = await CarnetAsync(e, user, aujourdhui, ct);
        var bal = await BalanceAsync(e, user, aujourdhui, ct);

        var debutAnnee = new DateTime(annee, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var debutJour = new DateOnly(annee, 1, 1);
        var affaires = await perimetre.Affaires(user).AsNoTracking()
            .Where(x => (e == null || x.Entite == e) && (x.CreatedAt >= debutAnnee || x.DateAccroche >= debutJour || StatutsAffaire.Ouverts.Contains(x.Statut)))
            .ToListAsync(ct);
        var ficheIds = affaires.Select(x => x.FicheId).Distinct().ToList();
        var clients = await db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.RaisonSociale, ct);
        var noms = await ChiffreAffairesEndpoints.NomsEquipeAsync(db);
        return Construire(aujourdhui, e, suivi, lu, bal, affaires, clients, noms);
    }

    /// <summary>
    /// Construit le rapport à partir des lectures. Une ligne par commercial suivi (ordre alphabétique), puis une ligne pour le reste (autres
    /// personnes, « Non affecté », clients sans titulaire) quand elle porte un chiffre : chaque total du rapport égale celui de l'écran
    /// correspondant (CA de l'année, carnet, balance). Réalisation = réalisé ÷ attendu à date (lot 9a) ; taux de transformation = affaires
    /// accrochées ÷ affaires prospectées (créées) dans l'année (Accroch') ; carnet en mois de CA = reste ÷ CA mensuel moyen des trois derniers
    /// mois complets du commercial (<see cref="Carnet.Visibilite"/>) ; plus de 40 jours = tranches à partir de « 40 à 60 j » ; total = total de la
    /// balance (les impayés y sont déjà, décision D15) ; impayés = retours non régularisés.
    /// </summary>
    public static ModeleRapport Construire(DateOnly aujourdhui, string? entite, SuiviEquipe suivi, CarnetLu carnetLu, BalanceLue bal, IReadOnlyList<Affaire> affaires,
        IReadOnlyDictionary<Guid, string> clients, IReadOnlyDictionary<Guid, string> noms)
    {
        var annee = suivi.Annee;
        var mois = aujourdhui.Year == annee ? aujourdhui.Month : 12;
        var ids = suivi.Commerciaux.Select(c => c.CommercialId).ToHashSet();
        bool Autre(Guid? id) => id is not { } i || !ids.Contains(i);

        // Chiffre d'affaires
        var ca = suivi.Commerciaux.Select(s => new LigneRapportCa(s.CommercialId, s.Nom, s.CaMois, s.Realise, s.Attendu, s.Realisation,
            suivi.Lignes.Where(l => l.CommercialId == s.CommercialId).Select(l => l.Ligne.ClientId).Distinct().Count(), s.Objectif)).ToList();
        var caAutres = suivi.Lignes.Where(l => Autre(l.CommercialId)).ToList();
        if (caAutres.Count > 0)
            ca.Add(new LigneRapportCa(null, LibelleAutres, caAutres.Where(l => l.Ligne.Date.Month == mois).Sum(l => l.Montant), caAutres.Sum(l => l.Montant), 0, 0,
                caAutres.Select(l => l.Ligne.ClientId).Distinct().Count(), 0));

        // Affaires et carnet
        LigneRapportAffaires Affaires(Guid? id, string nom, Func<Guid, bool> de)
        {
            var leurs = affaires.Where(a => de(a.CommercialId)).ToList();
            var prospectees = leurs.Count(a => a.CreatedAt.Year == annee);
            var accrochees = leurs.Count(a => a.DateAccroche?.Year == annee);
            var reste = carnetLu.Lignes.Where(l => de(l.Affaire.CommercialId)).Sum(l => l.Valeur.Reste);
            var caTrois = carnetLu.CaTroisMois.Where(l => l.CommercialId is { } c ? de(c) : id is null).Sum(l => l.Montant);
            return new LigneRapportAffaires(id, nom, prospectees, accrochees, Statistiques.Pourcentage(accrochees, prospectees), reste, Carnet.Visibilite(reste, caTrois));
        }
        var aff = suivi.Commerciaux.Select(s => Affaires(s.CommercialId, s.Nom, c => c == s.CommercialId)).ToList();
        var affAutres = Affaires(null, LibelleAutres, c => !ids.Contains(c));
        if (affAutres.Prospectees + affAutres.Accrochees > 0 || affAutres.Carnet != 0) aff.Add(affAutres);

        // Recouvrement
        LigneRapportRecouvrement Recouvrement(Guid? id, string nom, IReadOnlyList<LigneBalanceVue> lignes)
        {
            var s = SoldeBalance.Somme(lignes.Select(l => l.Ligne.Solde));
            var impayes = bal.RetoursEnCours.Where(r => lignes.Any(l => l.Ligne.PartenaireId == r.ClientId && l.Ligne.Entite == r.Entite)).Sum(r => r.Montant);
            return new LigneRapportRecouvrement(id, nom, s.Plus60 + s.Tranches[TranchesBalance.Plus60 - 1], s.Plus60, impayes, lignes.Sum(l => l.Ligne.Recouvre7j), s.Total);
        }
        var rec = suivi.Commerciaux.Select(s => Recouvrement(s.CommercialId, s.Nom, bal.Lignes.Where(l => l.CommercialId == s.CommercialId).ToList())).ToList();
        var recAutres = bal.Lignes.Where(l => Autre(l.CommercialId)).ToList();
        if (recAutres.Count > 0) rec.Add(Recouvrement(null, LibelleSansCommercial, recAutres));

        // Affaires en cours (contact à négociation), par commercial puis par date de création.
        var enCours = affaires.Where(a => StatutsAffaire.Ouverts.Contains(a.Statut))
            .Select(a => new { a, nom = noms.GetValueOrDefault(a.CommercialId) ?? a.CommercialNom })
            .OrderBy(x => x.nom).ThenBy(x => x.a.CreatedAt)
            .Select(x => new AffaireEnCoursRapport(x.nom, x.a.Code, RefusEntite.Libelle(x.a.Entite), clients.GetValueOrDefault(x.a.FicheId, ""), x.a.Projet, x.a.Ville,
                x.a.CaEstime, Pipeline.Libelle(x.a.Statut), x.a.ProchaineAction, x.a.ProchaineActionDate))
            .ToList();

        return new ModeleRapport(annee, mois, Semaine(aujourdhui), aujourdhui, entite, ca, aff, rec, enCours);
    }

    // ---------- Mise en Excel (ClosedXML), présentation du « Rapport global » d'Accroch'

    private const string FormatDH = "#,##0;-#,##0;\"-\"";
    private const string FormatPourcent = "0%;-0%;\"-\"";
    private static readonly XLColor Sombre = XLColor.FromHtml("#16181D");
    private static readonly XLColor FondTotal = XLColor.FromHtml("#F2F1ED");

    /// <summary>Classeur à deux onglets : « Rapport global » (chiffre d'affaires, affaires, recouvrement, avec lignes de total) et « Affaires en cours ».</summary>
    public static byte[] Excel(ModeleRapport m, DateTime genereLe)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Rapport global");
        ws.ShowGridLines = false;
        ws.Style.Font.FontName = "Arial";
        ws.Style.Font.FontSize = 10;
        ws.Column(1).Width = 32;
        for (var c = 2; c <= 7; c++) ws.Column(c).Width = 18;

        ws.Cell(1, 1).Value = m.Titre;
        ws.Cell(1, 1).Style.Font.FontSize = 16;
        ws.Cell(1, 1).Style.Font.Bold = true;
        var societe = m.Entite is { } e ? RefusEntite.Libelle(e) : "toutes sociétés";
        ws.Cell(2, 1).Value = $"Direction technico-commerciale · {societe} · montants HT en DH · généré le {genereLe:dd/MM/yyyy} par PROGIX";
        ws.Cell(2, 1).Style.Font.Italic = true;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#5E636B");
        var ligne = 4;

        void Bloc(string titre, string[] entetes, IEnumerable<object?[]> lignes, string?[] formats, string?[] totaux)
        {
            ws.Cell(ligne, 1).Value = titre;
            ws.Cell(ligne, 1).Style.Font.FontSize = 12;
            ws.Cell(ligne, 1).Style.Font.Bold = true;
            ligne++;
            for (var i = 0; i < entetes.Length; i++)
            {
                var c = ws.Cell(ligne, i + 1);
                c.Value = entetes[i];
                c.Style.Font.Bold = true;
                c.Style.Font.FontColor = XLColor.White;
                c.Style.Fill.BackgroundColor = Sombre;
                c.Style.Alignment.WrapText = true;
                c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            ws.Row(ligne).Height = 30;
            var premiere = ligne + 1;
            foreach (var l in lignes)
            {
                ligne++;
                for (var i = 0; i < l.Length; i++)
                {
                    var c = ws.Cell(ligne, i + 1);
                    switch (l[i])
                    {
                        case string s when s.StartsWith('='): c.FormulaA1 = s[1..].Replace("{r}", ligne.ToString(CultureInfo.InvariantCulture)); break;
                        case string s: c.Value = s; break;
                        case decimal d: c.Value = d; break;
                        case int n: c.Value = n; break;
                        case null: break;
                        default: c.Value = l[i]!.ToString(); break;
                    }
                    if (formats[i] is { } f) c.Style.NumberFormat.Format = f;
                }
            }
            var derniere = ligne;
            ligne++;
            for (var i = 0; i < totaux.Length; i++)
            {
                var c = ws.Cell(ligne, i + 1);
                var col = ws.Column(i + 1).ColumnLetter();
                if (i == 0) c.Value = "Total";
                else if (totaux[i] == "sum") c.FormulaA1 = derniere >= premiere ? $"SUM({col}{premiere}:{col}{derniere})" : "0";
                else if (totaux[i] is { } f) c.FormulaA1 = f.Replace("{r}", ligne.ToString(CultureInfo.InvariantCulture));
                c.Style.Font.Bold = true;
                c.Style.Fill.BackgroundColor = FondTotal;
                if (formats[i] is { } fmt) c.Style.NumberFormat.Format = fmt;
            }
            ligne += 2;
        }

        Bloc("Chiffre d'affaires commercial HT",
            ["Nom du commercial", "CA du mois en cours", "Cumul annuel à ce jour", "Objectif annuel à ce jour", "Taux de réalisation", "Nombre de clients facturés", "Objectif annuel"],
            m.Ca.Select(l => new object?[] { l.Nom, l.CaMois, l.CumulAnnee, l.ObjectifADate, "=IF(D{r}=0,\"\",C{r}/D{r})", l.NombreClients, l.ObjectifAnnuel }),
            [null, FormatDH, FormatDH, FormatDH, FormatPourcent, "0", FormatDH],
            [null, "sum", "sum", "sum", "IF(D{r}=0,\"\",C{r}/D{r})", "sum", "sum"]);

        Bloc("Affaires",
            ["Nom du commercial", "Affaires prospectées (année)", "Affaires accrochées (année)", "Taux de transformation", "Carnet de commandes HT", "Carnet en mois de CA"],
            m.Affaires.Select(l => new object?[] { l.Nom, l.Prospectees, l.Accrochees, "=IF(B{r}=0,\"\",C{r}/B{r})", l.Carnet, l.CarnetEnMois }),
            [null, "0", "0", FormatPourcent, FormatDH, "0.0"],
            [null, "sum", "sum", "IF(B{r}=0,\"\",C{r}/B{r})", "sum", null]);

        Bloc($"Recouvrement (balance au {m.Au:dd/MM/yyyy}, TTC)",
            ["Nom du commercial", "Total facture +40 jrs", "Total facture +60 jrs", "Total impayés", "Total recouvrement de la semaine", "Total créances impayés compris"],
            m.Recouvrement.Select(l => new object?[] { l.Nom, l.Plus40, l.Plus60, l.Impayes, l.RecouvreSemaine, l.Total }),
            [null, FormatDH, FormatDH, FormatDH, FormatDH, FormatDH],
            [null, "sum", "sum", "sum", "sum", "sum"]);

        var wa = wb.AddWorksheet("Affaires en cours");
        wa.Style.Font.FontName = "Arial";
        wa.Style.Font.FontSize = 10;
        string[] entetesEnCours = ["TC", "Code", "Société", "Client", "Projet", "Ville", "CA estimé HT", "Statut", "Prochaine action", "Prévue le"];
        double[] largeurs = [22, 16, 16, 28, 28, 15, 15, 14, 32, 12];
        for (var i = 0; i < entetesEnCours.Length; i++)
        {
            var c = wa.Cell(1, i + 1);
            c.Value = entetesEnCours[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = Sombre;
            wa.Column(i + 1).Width = largeurs[i];
        }
        var r = 1;
        foreach (var a in m.EnCours)
        {
            r++;
            wa.Cell(r, 1).Value = a.Commercial;
            wa.Cell(r, 2).Value = a.Code;
            wa.Cell(r, 3).Value = a.Societe;
            wa.Cell(r, 4).Value = a.Client;
            wa.Cell(r, 5).Value = a.Projet;
            wa.Cell(r, 6).Value = a.Ville ?? "";
            if (a.CaEstime is { } montant and not 0) wa.Cell(r, 7).Value = montant;
            wa.Cell(r, 7).Style.NumberFormat.Format = FormatDH;
            wa.Cell(r, 8).Value = a.Statut;
            wa.Cell(r, 9).Value = a.ProchaineAction ?? "";
            if (a.PrevueLe is { } d) wa.Cell(r, 10).Value = d.ToDateTime(TimeOnly.MinValue);
            wa.Cell(r, 10).Style.NumberFormat.Format = "dd/mm/yyyy";
        }
        wa.SheetView.FreezeRows(1);
        wa.Range(1, 1, Math.Max(1, r), entetesEnCours.Length).SetAutoFilter();

        using var flux = new MemoryStream();
        wb.SaveAs(flux);
        return flux.ToArray();
    }
}
