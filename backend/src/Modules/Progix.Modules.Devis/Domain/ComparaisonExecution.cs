using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>Grandeurs comparées entre le devis validé et l'exécution (décidé le 2026-12-17).</summary>
public static class NaturesEcart
{
    public const string Prix = "prix";
    public const string Torons = "torons";
    public const string Surface = "surface";

    public static readonly IReadOnlyList<string> Toutes = [Prix, Torons, Surface];

    public static string Label(string nature) => nature switch { Prix => "Prix", Torons => "Nombre de torons", Surface => "Surface", _ => nature };
}

/// <summary>D'où vient l'exécution d'une dalle : la commande usine quand elle est saisie, sinon la pré-exécution.</summary>
public static class SourcesExecution
{
    public const string PreExecution = "pre_execution";
    public const string Commande = "commande_usine";
    /// <summary>Total d'un projet dont les dalles comparées viennent des deux sources.</summary>
    public const string Mixte = "mixte";

    public static string Label(string source) => source switch
    {
        Commande => "Commande usine", PreExecution => "Pré-exécution", Mixte => "Commande usine et pré-exécution", _ => source,
    };
}

/// <summary>Surface (m²), nombre de torons et montant hors taxe d'une dalle, au devis ou à l'exécution.</summary>
public record MesureDalle(decimal Surface, int Torons, decimal MontantHT);

/// <summary>Une dalle face au devis validé. Écart = exécution moins devis : positif quand l'exécution dépasse le devis (hausse).</summary>
public record ComparaisonDalle(Guid DalleId, string Reference, string Emplacement, MesureDalle? Devis, MesureDalle? Execution, string? Source)
{
    public bool Comparable => Devis is not null && Execution is not null;
    public decimal? EcartPrix => Comparable ? Execution!.MontantHT - Devis!.MontantHT : null;
    public int? EcartTorons => Comparable ? Execution!.Torons - Devis!.Torons : null;
    public decimal? EcartSurface => Comparable ? Execution!.Surface - Devis!.Surface : null;
    /// <summary>Hausse de prix : l'exécution coûte plus que le devis (au centime près).</summary>
    public bool Hausse => EcartPrix > ComparaisonExecution.Tolerance;
}

/// <summary>Écart relevé par le calcul, avant d'être confronté aux écarts déjà enregistrés. DalleId vide : le total du projet.</summary>
public record EcartCalcule(Guid DalleId, string Nature, string Source, decimal ValeurDevis, decimal ValeurExecution)
{
    public bool Hausse => Nature == NaturesEcart.Prix && ValeurExecution - ValeurDevis > ComparaisonExecution.Tolerance;
}

/// <summary>Comparaison du projet : les dalles, puis le total des dalles comparables (au devis et à l'exécution).</summary>
public record ComparaisonProjet(IReadOnlyList<ComparaisonDalle> Dalles)
{
    public IReadOnlyList<ComparaisonDalle> Comparables => Dalles.Where(d => d.Comparable).ToList();
    public MesureDalle? TotalDevis => Comparables.Count == 0 ? null
        : new(Comparables.Sum(d => d.Devis!.Surface), Comparables.Sum(d => d.Devis!.Torons), Comparables.Sum(d => d.Devis!.MontantHT));
    public MesureDalle? TotalExecution => Comparables.Count == 0 ? null
        : new(Comparables.Sum(d => d.Execution!.Surface), Comparables.Sum(d => d.Execution!.Torons), Comparables.Sum(d => d.Execution!.MontantHT));
    public bool Hausse => TotalDevis is not null && TotalExecution!.MontantHT - TotalDevis.MontantHT > ComparaisonExecution.Tolerance;
}

/// <summary>
/// Comparaison du devis validé à l'exécution, dalle par dalle et pour le projet (décidé le 2026-12-17) : nombre de torons, surface et prix.
/// L'exécution d'une dalle est sa commande usine (commandes non annulées) quand des tendons y sont saisis, sinon sa ligne de pré-exécution ;
/// sans l'une ni l'autre, rien à comparer.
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

    /// <summary>Nombre de torons commandés : tendons de chaque type × torons du type.</summary>
    public static int Torons(IEnumerable<SystemeCommandeResume> commande) => commande.Sum(s => s.Tendons * s.Torons);

    /// <summary>
    /// Prix de la commande usine d'une dalle : la formule du devis, avec les ancrages et la gaine commandés (somme des longueurs),
    /// le ratio actif de la pré-exécution (à défaut celui du devis) et le forfait figé du devis validé.
    /// </summary>
    public static (int PrixM2, decimal MontantHT) PrixCommande(IReadOnlyList<SystemeCommandeResume> commande, decimal surface, decimal ratioActif, decimal forfait)
    {
        var systemes = commande.Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();
        var prix = Calcul.PrixM2(systemes, surface, ratioActif, forfait);
        return (prix, Math.Round(prix * surface, 2));
    }

    public static ComparaisonProjet Comparer(DevisEntete devis, PreExecution? pre, IReadOnlyList<DalleResume> dalles) =>
        new(dalles.Select(d =>
        {
            var ld = devis.Lignes.FirstOrDefault(l => l.DalleId == d.Id);
            var lp = pre?.Lignes.FirstOrDefault(l => l.DalleId == d.Id);
            var mesureDevis = ld is null ? null : new MesureDalle(ld.Surface, Torons(ld.Systemes, d.DoublerAncrages), ld.MontantHT);
            MesureDalle? execution = null;
            string? source = null;
            if (d.Commande is { Count: > 0 } commande)
            {
                // Surface de la commande (celle du bon de livraison et de la facture), à défaut celle de la pré-exécution, puis de la dalle.
                var surface = d.SurfaceCommande is > 0 ? d.SurfaceCommande.Value : lp?.Surface ?? d.Surface;
                var ratio = lp is { RatioActif: > 0 } ? lp.RatioActif : ld?.RatioActif ?? 0;
                var (_, montant) = PrixCommande(commande, surface, ratio, devis.Forfait);
                execution = new MesureDalle(surface, Torons(commande), montant);
                source = SourcesExecution.Commande;
            }
            else if (lp is not null)
            {
                // Sans commande : la ligne de pré-exécution, torons comptés comme au devis (case « Doubler les ancrages » de la dalle).
                execution = new MesureDalle(lp.Surface, Torons(lp.Systemes, d.DoublerAncrages), lp.MontantHT);
                source = SourcesExecution.PreExecution;
            }
            return new ComparaisonDalle(d.Id, d.Reference, d.Emplacement, mesureDevis, execution, source);
        }).ToList());

    /// <summary>Écarts de la comparaison : chaque grandeur qui diffère, pour chaque dalle comparable et pour le total du projet (DalleId vide).</summary>
    public static IReadOnlyList<EcartCalcule> Ecarts(ComparaisonProjet c)
    {
        var liste = new List<EcartCalcule>();
        void Ajouter(Guid dalle, string source, MesureDalle dv, MesureDalle ex)
        {
            if (Math.Abs(ex.MontantHT - dv.MontantHT) > Tolerance) liste.Add(new(dalle, NaturesEcart.Prix, source, dv.MontantHT, ex.MontantHT));
            if (ex.Torons != dv.Torons) liste.Add(new(dalle, NaturesEcart.Torons, source, dv.Torons, ex.Torons));
            if (Math.Abs(ex.Surface - dv.Surface) > Tolerance) liste.Add(new(dalle, NaturesEcart.Surface, source, dv.Surface, ex.Surface));
        }
        foreach (var d in c.Comparables) Ajouter(d.DalleId, d.Source!, d.Devis!, d.Execution!);
        if (c.TotalDevis is { } td)
        {
            var sources = c.Comparables.Select(d => d.Source!).Distinct().ToList();
            Ajouter(Guid.Empty, sources.Count == 1 ? sources[0] : SourcesExecution.Mixte, td, c.TotalExecution!);
        }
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
/// Écart relevé entre le devis validé et l'exécution d'un projet, pour une dalle (ou le total du projet : DalleId vide) et une grandeur.
/// On peut y ajouter un motif : qui, quand, et les valeurs de l'écart au moment du motif. Un motif ne couvre l'écart que tant que ses valeurs ne changent pas.
/// </summary>
public class EcartExecution : Entity
{
    public Guid ProjetId { get; set; }
    /// <summary>Dalle de l'écart ; Guid.Empty pour le total du projet.</summary>
    public Guid DalleId { get; set; }
    public string Nature { get; set; } = NaturesEcart.Prix;
    public string Source { get; set; } = SourcesExecution.Commande;
    public decimal ValeurDevis { get; set; }
    public decimal ValeurExecution { get; set; }
    /// <summary>Moment où l'écart est apparu avec ses valeurs actuelles : l'avis au chef de projet part de là.</summary>
    public DateTime DetecteLe { get; set; }
    /// <summary>Faux quand l'écart a disparu (devis et exécution de nouveau égaux) : gardé pour l'historique de ses motifs.</summary>
    public bool Actif { get; set; } = true;
    public List<MotifEcart> Motifs { get; set; } = [];

    public bool Hausse => Nature == NaturesEcart.Prix && ValeurExecution - ValeurDevis > ComparaisonExecution.Tolerance;

    /// <summary>Vrai si le dernier motif porte sur les valeurs actuelles de l'écart.</summary>
    public bool Justifie => Motifs.LastOrDefault() is { } m && m.ValeurDevis == ValeurDevis && m.ValeurExecution == ValeurExecution;

    /// <summary>Hausse de prix encore sans motif : elle est signalée au chef de projet.</summary>
    public bool ASignaler => Actif && Hausse && !Justifie;
}

public class MotifEcart
{
    public DateTime Le { get; set; }
    public string Par { get; set; } = "";
    public string Texte { get; set; } = "";
    public decimal ValeurDevis { get; set; }
    public decimal ValeurExecution { get; set; }
}
