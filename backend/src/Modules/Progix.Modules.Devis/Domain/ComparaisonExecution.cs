using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>Grandeurs relevées entre le devis validé et la pré-exécution (décidé le 2026-12-17, sans la commande usine depuis le 2026-12-22).</summary>
public static class NaturesEcart
{
    public const string Prix = "prix";
    public const string Torons = "torons";
    public const string Surface = "surface";
    /// <summary>Poids des aciers d'un projet Poutre (2026-12-31).</summary>
    public const string Poids = "poids";

    public static readonly IReadOnlyList<string> Toutes = [Prix, Torons, Surface, Poids];

    public static string Label(string nature) => nature switch { Prix => "Prix", Torons => "Nombre de torons", Surface => "Surface", Poids => "Poids", _ => nature };
}

/// <summary>
/// Source d'un écart relevé. Depuis le 2026-12-22 la comparaison ne porte que sur le devis et la pré-exécution ;
/// les écarts plus anciens relevés sur la commande usine (seule ou mêlée) sont fermés et gardés pour l'historique de leurs motifs.
/// </summary>
public static class SourcesExecution
{
    public const string PreExecution = "pre_execution";
    /// <summary>Historique seulement.</summary>
    public const string Commande = "commande_usine";
    /// <summary>Historique seulement.</summary>
    public const string Mixte = "mixte";

    public static string Label(string source) => source switch
    {
        Commande => "Commande usine", PreExecution => "Pré-exécution", Mixte => "Commande usine et pré-exécution", _ => source,
    };
}

/// <summary>Surface (m²), ratios actif et passif (kg/m²), nombre de torons et d'ancrages, prix au m² et montant hors taxe d'une dalle ou d'un total, au devis ou en pré-exécution.</summary>
/// <param name="RatioPassif">Zéro : non renseigné (2026-12-25), jamais un écart.</param>
/// <param name="Ancrages">Ancrages comptés tels qu'ils sont chiffrés, doublés ou non.</param>
public record MesureDalle(decimal Surface, int Torons, decimal MontantHT, decimal RatioActif = 0, decimal PrixM2 = 0, decimal RatioPassif = 0, decimal Ancrages = 0, decimal Poids = 0)
{
    /// <summary>Écart affiché dans tout l'onglet (décidé le 2026-12-11) : devis moins pré-exécution, négatif quand la pré-exécution dépasse le devis.</summary>
    public static MesureDalle Ecart(MesureDalle devis, MesureDalle pre) =>
        new(devis.Surface - pre.Surface, devis.Torons - pre.Torons, devis.MontantHT - pre.MontantHT, devis.RatioActif - pre.RatioActif, devis.PrixM2 - pre.PrixM2,
            devis.RatioPassif > 0 && pre.RatioPassif > 0 ? devis.RatioPassif - pre.RatioPassif : 0, devis.Ancrages - pre.Ancrages, devis.Poids - pre.Poids);

    /// <summary>Total de plusieurs dalles : ratios pondérés par la surface, prix moyen au m².</summary>
    /// <param name="passif">Dalles au ratio passif connu des deux côtés, seules à entrer dans le sien.</param>
    public static MesureDalle Total(IReadOnlyCollection<MesureDalle> l, IReadOnlyCollection<MesureDalle> passif)
    {
        static decimal Pondere(IReadOnlyCollection<MesureDalle> l, Func<MesureDalle, decimal> ratio) =>
            l.Sum(m => m.Surface) is > 0 and var s ? Math.Round(l.Sum(m => ratio(m) * m.Surface) / s, 2) : 0;
        var surface = l.Sum(m => m.Surface);
        var montant = l.Sum(m => m.MontantHT);
        return new(surface, l.Sum(m => m.Torons), montant,
            Pondere(l, m => m.RatioActif), surface > 0 ? Math.Round(montant / surface, 2) : 0, Pondere(passif, m => m.RatioPassif), l.Sum(m => m.Ancrages), l.Sum(m => m.Poids));
    }
}

/// <summary>Ancrages d'un type (S4, S7...) au devis et en pré-exécution.</summary>
public record EcartAncrages(int Torons, decimal Devis, decimal PreExecution)
{
    /// <summary>Réunit par type, dans l'ordre des types, les ancrages des deux côtés.</summary>
    public static IReadOnlyList<EcartAncrages> ParType(IEnumerable<EcartAncrages> l) =>
        l.GroupBy(a => a.Torons).OrderBy(g => g.Key).Select(g => new EcartAncrages(g.Key, g.Sum(a => a.Devis), g.Sum(a => a.PreExecution))).ToList();

    public static IReadOnlyList<EcartAncrages> QuiDifferent(IEnumerable<EcartAncrages> l) => ParType(l).Where(a => a.Devis != a.PreExecution).ToList();
}

/// <summary>Une dalle du devis validé face à la pré-exécution.</summary>
public record ComparaisonDalle(Guid DalleId, string Reference, string Emplacement, MesureDalle? Devis, MesureDalle? PreExecution, IReadOnlyList<EcartAncrages>? Ancrages = null)
{
    public bool Comparable => Devis is not null && PreExecution is not null;
    /// <summary>Devis moins pré-exécution, ou null si la dalle manque d'un côté.</summary>
    public MesureDalle? Ecart => Comparable ? MesureDalle.Ecart(Devis!, PreExecution!) : null;
    /// <summary>Types d'ancrage dont le nombre diffère ; vide si la dalle manque d'un côté.</summary>
    public IReadOnlyList<EcartAncrages> AncragesQuiDifferent => Comparable ? EcartAncrages.QuiDifferent(Ancrages ?? []) : [];
    /// <summary>Hausse de prix : la pré-exécution coûte plus que le devis (au centime près).</summary>
    public bool Hausse => -Ecart?.MontantHT > ComparaisonExecution.Tolerance;
}

/// <summary>Écart relevé par le calcul, avant d'être confronté aux écarts déjà enregistrés. DalleId vide : le total du projet.</summary>
public record EcartCalcule(Guid DalleId, string Nature, string Source, decimal ValeurDevis, decimal ValeurExecution)
{
    public bool Hausse => Nature == NaturesEcart.Prix && ValeurExecution - ValeurDevis > ComparaisonExecution.Tolerance;
}

/// <summary>Comparaison du projet : les dalles, puis le total des dalles présentes au devis et en pré-exécution.</summary>
public record ComparaisonProjet(IReadOnlyList<ComparaisonDalle> Dalles)
{
    public IReadOnlyList<ComparaisonDalle> Comparables => Dalles.Where(d => d.Comparable).ToList();
    public MesureDalle? TotalDevis => Total(d => d.Devis!);
    public MesureDalle? TotalPreExecution => Total(d => d.PreExecution!);
    public MesureDalle? EcartTotal => TotalDevis is { } devis ? MesureDalle.Ecart(devis, TotalPreExecution!) : null;
    public IReadOnlyList<EcartAncrages> AncragesQuiDifferent => EcartAncrages.QuiDifferent(Comparables.SelectMany(d => d.Ancrages ?? []));

    private MesureDalle? Total(Func<ComparaisonDalle, MesureDalle> cote) => Comparables is not { Count: > 0 } l ? null
        : MesureDalle.Total(l.Select(cote).ToList(), l.Where(d => d.Devis!.RatioPassif > 0 && d.PreExecution!.RatioPassif > 0).Select(cote).ToList());

    public bool Hausse => TotalDevis is not null && TotalPreExecution!.MontantHT - TotalDevis.MontantHT > ComparaisonExecution.Tolerance;
}

/// <summary>
/// Comparaison du devis validé à la pré-exécution, dalle par dalle et pour le projet : surface, ratios actif et passif, nombre de torons et d'ancrages,
/// prix au m² et montant.
/// La commande usine n'y entre plus (décidé le 2026-12-22) ; sans pré-exécution, rien à comparer.
/// </summary>
public static class ComparaisonExecution
{
    public const decimal Tolerance = 0.005m;

    /// <summary>
    /// Nombre de torons d'une ligne chiffrée (devis ou pré-exécution) : tendons de chaque type × torons du type. Les ancrages d'une ligne comptent un tendon chacun,
    /// deux sur une dalle qui double ses ancrages (case « Doubler les ancrages »).
    /// </summary>
    public static int Torons(IEnumerable<SystemeLigne> systemes, bool doublerAncrages) =>
        (int)Math.Round(systemes.Sum(s => s.Ancrages / AncragesDalle.ParTendon(doublerAncrages) * s.Torons), MidpointRounding.AwayFromZero);

    public static ComparaisonProjet Comparer(DevisEntete devis, PreExecution? pre, IReadOnlyList<DalleResume> dalles) =>
        new(dalles.Select(d =>
        {
            var ld = devis.Lignes.FirstOrDefault(l => l.DalleId == d.Id);
            var lp = pre?.Lignes.FirstOrDefault(l => l.DalleId == d.Id);
            if (devis.ParPoutres)
            {
                // Poutres : poids, ancrages et montant ; ni surface, ni torons, ni ratio.
                static MesureDalle Mesure(decimal montant, IReadOnlyList<PoutreLigne> poutres) =>
                    new(0, 0, montant, Ancrages: poutres.Sum(p => p.Systemes.Sum(s => s.Ancrages)), Poids: poutres.Sum(p => p.Poids));
                static IEnumerable<SystemeLigne> Systemes(List<PoutreLigne>? poutres) => (poutres ?? []).SelectMany(p => p.Systemes);
                return new ComparaisonDalle(d.Id, d.Reference, d.Emplacement,
                    ld is null ? null : Mesure(ld.MontantHT, ld.Poutres), lp is null ? null : Mesure(lp.MontantHT, lp.Poutres),
                    EcartAncrages.ParType([.. Systemes(ld?.Poutres).Select(s => new EcartAncrages(s.Torons, s.Ancrages, 0)), .. Systemes(lp?.Poutres).Select(s => new EcartAncrages(s.Torons, 0, s.Ancrages))]));
            }
            return new ComparaisonDalle(d.Id, d.Reference, d.Emplacement,
                ld is null ? null : new MesureDalle(ld.Surface, Torons(ld.Systemes, d.DoublerAncrages), ld.MontantHT, ld.RatioActif, ld.PrixM2, ld.RatioPassif, ld.Systemes.Sum(s => s.Ancrages)),
                lp is null ? null : new MesureDalle(lp.Surface, Torons(lp.Systemes, d.DoublerAncrages), lp.MontantHT, lp.RatioActif, lp.PrixM2, lp.RatioPassif, lp.Systemes.Sum(s => s.Ancrages)),
                EcartAncrages.ParType([.. (ld?.Systemes ?? []).Select(s => new EcartAncrages(s.Torons, s.Ancrages, 0)), .. (lp?.Systemes ?? []).Select(s => new EcartAncrages(s.Torons, 0, s.Ancrages))]));
        }).ToList());

    /// <summary>
    /// Écarts à relever et à motiver : montant, torons et surface qui diffèrent, pour chaque dalle comparable et pour le total du projet (DalleId vide).
    /// Les ratios, les ancrages et le prix au m² s'affichent sans être relevés à part : ils expliquent.
    /// </summary>
    public static IReadOnlyList<EcartCalcule> Ecarts(ComparaisonProjet c)
    {
        var liste = new List<EcartCalcule>();
        void Ajouter(Guid dalle, MesureDalle dv, MesureDalle pre)
        {
            if (Math.Abs(pre.MontantHT - dv.MontantHT) > Tolerance) liste.Add(new(dalle, NaturesEcart.Prix, SourcesExecution.PreExecution, dv.MontantHT, pre.MontantHT));
            if (pre.Torons != dv.Torons) liste.Add(new(dalle, NaturesEcart.Torons, SourcesExecution.PreExecution, dv.Torons, pre.Torons));
            if (Math.Abs(pre.Surface - dv.Surface) > Tolerance) liste.Add(new(dalle, NaturesEcart.Surface, SourcesExecution.PreExecution, dv.Surface, pre.Surface));
            if (Math.Abs(pre.Poids - dv.Poids) > Tolerance) liste.Add(new(dalle, NaturesEcart.Poids, SourcesExecution.PreExecution, dv.Poids, pre.Poids));
        }
        foreach (var d in c.Comparables) Ajouter(d.DalleId, d.Devis!, d.PreExecution!);
        if (c.TotalDevis is { } td) Ajouter(Guid.Empty, td, c.TotalPreExecution!);
        // Valeurs au centime, comme en base : un écart relu ne doit pas paraître changé.
        return liste.Select(e => e with { ValeurDevis = Math.Round(e.ValeurDevis, 2), ValeurExecution = Math.Round(e.ValeurExecution, 2) }).ToList();
    }

    /// <summary>
    /// Confronte les écarts calculés aux écarts enregistrés du projet : un nouvel écart est créé, un écart dont les valeurs changent est mis à jour
    /// (et relevé de nouveau : son motif ne le couvre plus), un écart disparu est clos. Renvoie les écarts à ajouter.
    /// </summary>
    public static List<EcartExecution> Relever(Guid projetId, List<EcartExecution> existants, IReadOnlyList<EcartCalcule> calcules, DateTime maintenant)
    {
        var nouveaux = new List<EcartExecution>();
        foreach (var e in calcules)
        {
            var x = existants.FirstOrDefault(y => y.DalleId == e.DalleId && y.Nature == e.Nature);
            if (x is null)
            {
                nouveaux.Add(new EcartExecution
                {
                    ProjetId = projetId, DalleId = e.DalleId, Nature = e.Nature, Source = e.Source, ValeurDevis = e.ValeurDevis, ValeurExecution = e.ValeurExecution,
                    DetecteLe = maintenant, Actif = true,
                });
                continue;
            }
            if (x.Actif && x.ValeurDevis == e.ValeurDevis && x.ValeurExecution == e.ValeurExecution && x.Source == e.Source) continue;
            x.Source = e.Source; x.ValeurDevis = e.ValeurDevis; x.ValeurExecution = e.ValeurExecution;
            x.Actif = true; x.DetecteLe = maintenant; x.UpdatedAt = maintenant;
        }
        foreach (var x in existants.Where(x => x.Actif && !calcules.Any(e => e.DalleId == x.DalleId && e.Nature == x.Nature)))
        {
            x.Actif = false; x.UpdatedAt = maintenant;
        }
        return nouveaux;
    }
}

/// <summary>
/// Écart relevé entre le devis validé et la pré-exécution d'un projet, pour une dalle (ou le total du projet : DalleId vide) et une grandeur.
/// On peut y ajouter un motif : qui, quand, et les valeurs de l'écart au moment du motif. Un motif ne couvre l'écart que tant que ses valeurs ne changent pas.
/// </summary>
public class EcartExecution : Entity
{
    public Guid ProjetId { get; set; }
    /// <summary>Dalle de l'écart ; Guid.Empty pour le total du projet.</summary>
    public Guid DalleId { get; set; }
    public string Nature { get; set; } = NaturesEcart.Prix;
    public string Source { get; set; } = SourcesExecution.PreExecution;
    public decimal ValeurDevis { get; set; }
    /// <summary>Valeur en pré-exécution (à l'exécution pour un écart d'avant le 2026-12-22).</summary>
    public decimal ValeurExecution { get; set; }
    /// <summary>Moment où l'écart est apparu avec ses valeurs actuelles : l'avis de dépassement part de là.</summary>
    public DateTime DetecteLe { get; set; }
    /// <summary>Faux quand l'écart a disparu (devis et pré-exécution de nouveau égaux) : gardé pour l'historique de ses motifs.</summary>
    public bool Actif { get; set; } = true;
    public List<MotifEcart> Motifs { get; set; } = [];

    public bool Hausse => Nature == NaturesEcart.Prix && ValeurExecution - ValeurDevis > ComparaisonExecution.Tolerance;

    /// <summary>Vrai si le dernier motif porte sur les valeurs actuelles de l'écart.</summary>
    public bool Justifie => Motifs.LastOrDefault() is { } m && m.ValeurDevis == ValeurDevis && m.ValeurExecution == ValeurExecution;
}

public class MotifEcart
{
    public DateTime Le { get; set; }
    public string Par { get; set; } = "";
    public string Texte { get; set; } = "";
    public decimal ValeurDevis { get; set; }
    public decimal ValeurExecution { get; set; }
}
