using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

public static class EtatsPreExecution
{
    public const string EnCours = "en_cours";
    public const string Validee = "validee";
}

/// <summary>
/// Pré-exécution d'un projet : le chiffrage du devis refait sur les plans d'étude, après la validation du devis par le client.
/// Mêmes ratios, systèmes et formule de prix que le devis, sans impression, remise, modalités ni envoi.
/// Le forfait est celui du devis validé : l'écart avec le devis vient donc des seules quantités.
/// Une pré-exécution par projet.
/// </summary>
public class PreExecution : Entity
{
    public Guid ProjetId { get; set; }
    /// <summary>Devis validé auquel la pré-exécution se compare.</summary>
    public Guid DevisId { get; set; }
    public string DevisNumero { get; set; } = "";
    public int DevisVersion { get; set; }
    public string Etat { get; set; } = EtatsPreExecution.EnCours;
    public decimal Forfait { get; set; }
    public decimal SurfaceTotale { get; set; }
    public decimal TotalHT { get; set; }
    /// <summary>Projet Poutre : mêmes poutres que le devis validé, et son coefficient.</summary>
    public bool ParPoutres { get; set; }
    public decimal CoefficientPoutre { get; set; }
    public string CreePar { get; set; } = "";
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public List<LignePreExecution> Lignes { get; set; } = [];
}

public class LignePreExecution : Entity
{
    public Guid PreExecutionId { get; set; }
    public Guid DalleId { get; set; }
    public int Ordre { get; set; }
    public string Reference { get; set; } = "";
    public string Emplacement { get; set; } = "";
    /// <summary>Surface chiffrée : celle saisie dans la pré-exécution, à défaut celle de la dalle du projet.</summary>
    public decimal Surface { get; set; }
    /// <summary>
    /// Surface saisie dans la pré-exécution (décidé le 2026-12-17, comme sur un devis) quand les nouveaux plans en donnent une autre ;
    /// null : la surface de la dalle du projet.
    /// </summary>
    public decimal? SurfaceSaisie { get; set; }
    public decimal RatioActif { get; set; }
    public decimal RatioPassif { get; set; }
    public List<SystemeLigne> Systemes { get; set; } = [];
    public List<PoutreLigne> Poutres { get; set; } = [];
    public int PrixM2 { get; set; }
    public decimal MontantHT { get; set; }
}

/// <summary>
/// Écart d'une dalle entre le devis validé et la pré-exécution : devis moins pré-exécution.
/// Positif quand le devis dépasse la pré-exécution, négatif sinon. MontantDevis null : dalle absente du devis.
/// </summary>
public record EcartDalle(Guid DalleId, decimal? MontantDevis, decimal MontantPreExecution, decimal? RatioActifDevis, decimal RatioActifPreExecution)
{
    public decimal Ecart => (MontantDevis ?? 0) - MontantPreExecution;
}

public static class PreExecutions
{
    /// <summary>
    /// Pré-exécution de départ : une ligne par dalle actuelle du projet, avec les ratios et systèmes du devis validé.
    /// Une dalle ajoutée après le devis part à zéro.
    /// </summary>
    public static PreExecution Initialiser(DevisEntete devis, Guid projetId, IReadOnlyList<DalleResume> dalles, string par)
    {
        var p = new PreExecution
        {
            ProjetId = projetId, DevisId = devis.Id, DevisNumero = devis.Numero, DevisVersion = devis.Version, Forfait = devis.Forfait, CreePar = par,
            ParPoutres = devis.ParPoutres, CoefficientPoutre = devis.CoefficientPoutre,
            Lignes = dalles.Select((dalle, i) =>
            {
                var l = devis.Lignes.FirstOrDefault(x => x.DalleId == dalle.Id);
                return new LignePreExecution
                {
                    DalleId = dalle.Id, Ordre = i, Reference = dalle.Reference, Emplacement = dalle.Emplacement, Surface = dalle.Surface,
                    Poutres = Poutres.Copier(l?.Poutres ?? [], avecLecture: false),
                    RatioActif = l?.RatioActif ?? 0, RatioPassif = l?.RatioPassif ?? 0,
                    Systemes = l?.Systemes.Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList() ?? [],
                };
            }).ToList(),
        };
        Recalculer(p);
        return p;
    }

    /// <summary>
    /// Aligne les lignes sur les dalles actuelles du projet : référence, niveau et surface viennent de la dalle (sauf surface saisie),
    /// une dalle ajoutée entre à zéro, une dalle retirée du projet sort de la pré-exécution.
    /// </summary>
    public static void Synchroniser(PreExecution p, IReadOnlyList<DalleResume> dalles)
    {
        p.Lignes.RemoveAll(l => dalles.All(d => d.Id != l.DalleId));
        for (var i = 0; i < dalles.Count; i++)
        {
            var dalle = dalles[i];
            var l = p.Lignes.FirstOrDefault(x => x.DalleId == dalle.Id);
            if (l is null) p.Lignes.Add(l = new LignePreExecution { PreExecutionId = p.Id, DalleId = dalle.Id });
            l.Ordre = i; l.Reference = dalle.Reference; l.Emplacement = dalle.Emplacement; l.Surface = p.ParPoutres ? 0 : l.SurfaceSaisie ?? dalle.Surface;
        }
    }

    /// <summary>
    /// Reprise des exports ADAPT de la pré-exécution, comme à la création d'un devis : PTTotal pour le ratio actif et les câbles
    /// (ancrages, gaines), RebarTotal pour le ratio passif. Sans export, la ligne reste telle quelle.
    /// La surface du PTTotal, arrondie au m², devient la surface saisie de la ligne (décidé le 2026-12-22) ; si c'est celle de la dalle, la ligne suit la dalle.
    /// </summary>
    /// <param name="surfaceDalle">Surface de la dalle du projet, que la reprise ne modifie jamais.</param>
    public static bool ReprendreAdapt(LignePreExecution l, AdaptResume? a, decimal surfaceDalle)
    {
        if (a is null) return false;
        if (a.AvecPt)
        {
            l.RatioActif = a.RatioActif;
            if (a.SurfaceLue is > 0 and var lue) SaisirSurface(l, SurfaceAdapt.Meme(surfaceDalle, lue) ? 0 : SurfaceAdapt.Reprise(lue), surfaceDalle);
            l.Systemes = a.Systemes.OrderBy(s => s.Torons).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();
        }
        if (a.AvecRebar) l.RatioPassif = a.RatioPassif;
        return a.AvecPt || a.AvecRebar;
    }

    /// <summary>
    /// Surface saisie d'une ligne : gardée seulement si elle diffère de celle de la dalle (0 ou vide : la surface de la dalle).
    /// </summary>
    public static void SaisirSurface(LignePreExecution l, decimal saisie, decimal surfaceDalle)
    {
        var s = Math.Round(saisie, 2);
        l.SurfaceSaisie = s > 0 && s != surfaceDalle ? s : null;
        l.Surface = l.SurfaceSaisie ?? surfaceDalle;
    }

    /// <summary>Prix au m² et montants avec la formule du devis et le forfait figé du devis validé.</summary>
    public static void Recalculer(PreExecution p)
    {
        foreach (var l in p.Lignes)
        {
            if (p.ParPoutres)
            {
                l.Surface = 0; l.PrixM2 = 0;
                l.MontantHT = Poutres.Chiffrer(l.Poutres, p.CoefficientPoutre);
                continue;
            }
            l.PrixM2 = Calcul.PrixM2(l.Systemes, l.Surface, l.RatioActif, p.Forfait);
            l.MontantHT = Math.Round(l.PrixM2 * l.Surface, 2);
        }
        p.SurfaceTotale = p.Lignes.Sum(l => l.Surface);
        p.TotalHT = p.Lignes.Sum(l => l.MontantHT);
    }

    /// <summary>Écarts par dalle de la pré-exécution, dans son ordre, face aux lignes du devis validé.</summary>
    public static IReadOnlyList<EcartDalle> Ecarts(PreExecution p, IReadOnlyList<LigneDevis> devis) =>
        p.Lignes.OrderBy(l => l.Ordre).Select(l =>
        {
            var d = devis.FirstOrDefault(x => x.DalleId == l.DalleId);
            return new EcartDalle(l.DalleId, d?.MontantHT, l.MontantHT, d?.RatioActif, l.RatioActif);
        }).ToList();
}
