using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Une ligne de la commande à créer depuis les plans de câblage : longueur tracée, surlongueur et longueur commandée.</summary>
public record LigneApercu(string Numero, int Torons, string Sens, decimal Tracee, int Actives, decimal Surlongueur, decimal Longueur, int Ancrages, string? EtiquettePt = null);

/// <summary>Total par orientation et par système, pour contrôler d'un coup d'oeil avant l'import.</summary>
public record RecapApercu(string Sens, int Torons, int Cables, decimal Longueur);

/// <summary>
/// Commande proposée à partir des plans de câblage DXF (X, Y et câbles inclinés), recoupée avec le PTTotal quand il est connu.
/// Rien n'est enregistré : c'est l'aperçu que l'utilisateur confirme.
/// </summary>
public class ApercuCablage
{
    public List<LigneApercu> Lignes { get; } = [];
    public List<RecapApercu> Recap { get; } = [];
    /// <summary>Bloquent l'import.</summary>
    public List<string> Erreurs { get; } = [];
    public List<string> Avertissements { get; } = [];
    /// <summary>Surface réelle lue sur les plans (région de dalle moins ouvertures), en m², ou null si absente.</summary>
    public decimal? SurfaceDxf { get; set; }
    /// <summary>Vrai si la surface des plans diffère de celle de la dalle : l'utilisateur décide de la modifier ou non.</summary>
    public bool SurfaceDifferente { get; set; }

    public bool Importable => Erreurs.Count == 0 && Lignes.Count > 0;

    /// <summary>
    /// Fichiers à lire parmi ceux d'une case (X, Y ou INC), donnés du plus récent au plus ancien : le dernier de chaque nom, DXF seulement.
    /// Sans aucun DXF, le dernier fichier, pour que son refus soit expliqué.
    /// </summary>
    public static List<int> ALire(IReadOnlyList<string> noms)
    {
        var dxf = Enumerable.Range(0, noms.Count).Where(i => noms[i].EndsWith(".dxf", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(i => noms[i].Trim().ToUpperInvariant()).ToList();
        return dxf.Count > 0 || noms.Count == 0 ? dxf : [0];
    }

    /// <summary>
    /// Plans d'une même case à retenir, donnés du plus récent au plus ancien : tous comptent (plan X et câbles inclinés, par exemple),
    /// sauf l'ancienne version d'un plan, reconnue à ce qu'au moins la moitié de ses tendons figurent sur un plan plus récent. Elle est écartée avec un avertissement.
    /// </summary>
    public static (List<PlanCablage> Gardes, List<string> Avertissements) Retenir(IEnumerable<PlanCablage> plans)
    {
        var gardes = new List<PlanCablage>(); var avis = new List<string>();
        foreach (var p in plans)
        {
            var numeros = p.Cables.Select(c => c.Numero).ToHashSet();
            var plusRecent = numeros.Count == 0 ? null : gardes.FirstOrDefault(g => 2 * g.Cables.Select(c => c.Numero).Distinct().Count(numeros.Contains) >= numeros.Count);
            if (plusRecent is null) gardes.Add(p);
            else avis.Add($"{p.Nom} n'est pas repris : ses tendons figurent sur un plan déposé après lui, {plusRecent.Nom}.");
        }
        return (gardes, avis);
    }

    /// <summary>
    /// Compose l'aperçu. La surlongueur (cm) s'ajoute à chaque extrémité active du câble ; les extrémités actives par câble viennent du PTTotal
    /// (colonne « Stressing ends », en moyenne par système), 1 à défaut de PTTotal. Les ancrages valent 1 par tendon, modifiables ensuite (décidé le 2026-12-03, comme le devis depuis le 2026-11-24).
    /// </summary>
    /// <summary>Écart de longueur toléré entre un câble du plan et son tendon du PTTotal, en mètres.</summary>
    public const decimal ToleranceLongueur = 0.05m;

    /// <summary>
    /// Apparie les câbles du plan et les tendons du PTTotal par leur numéro (l'étiquette « Tendon n » du PTTotal est le « #n » du plan).
    /// Type d'ancrage différent : bloquant. Tendon présent d'un seul côté : avertissement. La longueur du PTTotal est toujours reprise ;
    /// un écart de plus de 5 cm avec le plan est signalé, car elle sort du calcul d'ADAPT alors que l'association étiquette / câble du plan
    /// se déduit de la position des étiquettes (ambiguë entre câbles parallèles très proches).
    /// </summary>
    private static Dictionary<(string Sens, int Numero), TendonAdapt> Apparier(IReadOnlyList<PlanCablage> plans, IReadOnlyList<TendonAdapt> pt, ApercuCablage a)
    {
        var paires = new Dictionary<(string, int), TendonAdapt>();
        var parNumero = pt.Where(t => int.TryParse(t.Etiquette, out _)).GroupBy(t => int.Parse(t.Etiquette)).ToDictionary(g => g.Key, g => g.First());
        var vus = new HashSet<int>();
        foreach (var c in plans.SelectMany(p => p.Cables).OrderBy(c => Orientations.Rang(c.Orientation)).ThenBy(c => c.Numero))
        {
            if (!parNumero.TryGetValue(c.Numero, out var t)) { a.Avertissements.Add($"Tendon {c.Numero:00} ({c.Orientation}) absent du PTTotal."); continue; }
            vus.Add(c.Numero);
            if (t.Torons != c.Torons) { a.Erreurs.Add($"Tendon {c.Numero:00} : S{c.Torons} sur le plan de câblage, S{t.Torons} dans le PTTotal."); continue; }
            paires[(c.Orientation, c.Numero)] = t;
            if (Math.Abs(t.Longueur - c.Longueur) > ToleranceLongueur)
                a.Avertissements.Add($"Tendon {c.Numero:00} ({c.Orientation}) : {c.Longueur:0.00} m sur le plan de câblage, {t.Longueur:0.00} m dans le PTTotal ; la longueur du PTTotal est retenue.");
        }
        foreach (var t in pt.Where(t => !int.TryParse(t.Etiquette, out var n) || !vus.Contains(n)))
            if (!a.Erreurs.Any(e => e.StartsWith($"Tendon {t.Etiquette:00} ")))
                a.Avertissements.Add($"Tendon {t.Etiquette} du PTTotal (S{t.Torons}, {t.Longueur:0.00} m) absent des plans de câblage.");
        return paires;
    }

    /// <param name="ancragesParTendon">1, ou 2 sur une dalle dont la case « Doubler les ancrages » est cochée (décidé le 2026-12-17).</param>
    public static ApercuCablage Composer(IReadOnlyList<PlanCablage> plans, IReadOnlyList<SystemeAdapt>? pt, decimal surlongueurCm, decimal surfaceDalle, IReadOnlyList<TendonAdapt>? tendonsPt = null, int ancragesParTendon = 1)
    {
        var a = new ApercuCablage();
        if (plans.Count == 0) { a.Erreurs.Add("Aucun plan de câblage DXF n'est déposé dans le dossier de plans."); return a; }
        if (surlongueurCm < 0 || surlongueurCm > 200) a.Erreurs.Add("La surlongueur doit être comprise entre 0 et 200 cm.");

        foreach (var p in plans)
        {
            a.Erreurs.AddRange(p.Erreurs.Select(e => $"{p.Nom} : {e}"));
            a.Avertissements.AddRange(p.Avertissements.Select(e => $"{p.Nom} : {e}"));
        }
        // Une orientation peut compter plusieurs plans, et les câbles inclinés sont facultatifs ; il faut X et Y pour une commande complète.
        var complet = plans.Any(p => p.Orientation == "X") && plans.Any(p => p.Orientation == "Y");
        if (!complet)
            foreach (var manque in new[] { "X", "Y" }.Where(o => plans.All(p => p.Orientation != o)))
                a.Avertissements.Add($"Aucun plan de câblage {manque} : la commande ne contiendra que les tendons de {string.Join(" et ", plans.Select(p => p.Nom))}.");

        var actives = new Dictionary<int, int>();
        if (pt is not null)
            foreach (var s in pt.Where(s => s.Cables > 0))
                actives[s.Torons] = s.ExtremitesActives > 0 ? Math.Max(1, (int)Math.Round((double)s.ExtremitesActives / s.Cables, MidpointRounding.AwayFromZero)) : 1;

        // Un numéro de tendon est unique dans la dalle, tous plans confondus.
        foreach (var g in plans.SelectMany(p => p.Cables.Select(c => c.Numero).Distinct().Select(n => (Numero: n, p.Nom))).GroupBy(c => c.Numero).Where(g => g.Count() > 1))
            a.Erreurs.Add($"Le tendon {g.Key:00} figure sur plusieurs plans ({string.Join(", ", g.Select(c => c.Nom))}) : un numéro de tendon ne se commande qu'une fois.");

        var paires = tendonsPt is { Count: > 0 } && complet && a.Erreurs.Count == 0 ? Apparier(plans, tendonsPt, a) : [];
        foreach (var c in plans.SelectMany(p => p.Cables).OrderBy(c => Orientations.Rang(c.Orientation)).ThenBy(c => c.Numero))
        {
            // Extrémités actives : celles du tendon apparié dans le PTTotal, sinon la moyenne du système.
            paires.TryGetValue((c.Orientation, c.Numero), out var pair);
            var act = pair?.Actives ?? (actives.TryGetValue(c.Torons, out var n) ? n : 1);
            // Le PTTotal fait foi pour les longueurs : sa valeur est reprise dès que le tendon y figure.
            var longueur = pair?.Longueur ?? c.Longueur;
            var sur = Math.Round(act * surlongueurCm / 100m, 2);
            a.Lignes.Add(new LigneApercu(c.Numero.ToString("00"), c.Torons, c.Orientation, Math.Round(longueur, 2), act, sur, Math.Round(longueur + sur, 2), ancragesParTendon, pair?.Etiquette));
        }
        foreach (var g in a.Lignes.GroupBy(l => (l.Sens, l.Torons)).OrderBy(g => Orientations.Rang(g.Key.Sens)).ThenBy(g => g.Key.Torons))
            a.Recap.Add(new RecapApercu(g.Key.Sens, g.Key.Torons, g.Count(), g.Sum(l => l.Longueur)));

        // Recoupement avec le PTTotal : nombre de câbles par système.
        if (pt is not null && tendonsPt is not { Count: > 0 } && complet && a.Erreurs.Count == 0)
        {
            var dxf = a.Lignes.GroupBy(l => l.Torons).ToDictionary(g => g.Key, g => g.Count());
            foreach (var t in dxf.Keys.Union(pt.Select(s => s.Torons)).OrderBy(t => t))
            {
                var (d, p) = (dxf.GetValueOrDefault(t), pt.FirstOrDefault(s => s.Torons == t)?.Cables ?? 0);
                if (d != p) a.Avertissements.Add($"Système S{t} : {d} câble{(d > 1 ? "s" : "")} sur les plans DXF, {p} dans le PTTotal.");
            }
        }
        else if (pt is null && tendonsPt is not { Count: > 0 }) a.Avertissements.Add("Aucun PTTotal pour cette dalle : extrémités actives supposées à 1 par câble, recoupement impossible.");

        var surfaces = plans.Where(p => p.SurfaceNette is > 0).Select(p => Math.Round(p.SurfaceNette!.Value, 2)).Distinct().ToList();
        if (surfaces.Count > 1) a.Avertissements.Add($"Les plans ne donnent pas la même surface ({string.Join(" et ", surfaces.Select(s => s.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))))} m²).");
        a.SurfaceDxf = surfaces.Count > 0 ? surfaces.Max() : null;
        a.SurfaceDifferente = a.SurfaceDxf is { } sd && surfaceDalle > 0 && !SurfaceAdapt.Meme(Math.Round(surfaceDalle, 2), sd);
        return a;
    }
}
