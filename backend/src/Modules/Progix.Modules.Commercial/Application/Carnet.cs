using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>Origine du commandé d'une ligne du carnet.</summary>
public static class OriginesCarnet
{
    /// <summary>Commandé lu sur les pièces liées : devis validés des projets, commandes de vente en cours.</summary>
    public const string Pieces = "pieces";
    /// <summary>Affaire accrochée sans pièce PROGIX : son CA estimé, marqué « estimé, à relier » (décision D16).</summary>
    public const string Estime = "estime";
}

/// <summary>Commandé, livré et reste à livrer d'une affaire, en HT.</summary>
public sealed record ValeurCarnet(string Origine, decimal Commande, decimal Livre)
{
    /// <summary>Reste à livrer : commandé moins livré, jamais négatif (une surface livrée peut dépasser celle du devis).</summary>
    public decimal Reste => Math.Max(0, Commande - Livre);
}

/// <summary>Ligne du carnet : l'affaire, son client (partenaire, nul pour un prospect) et sa valeur.</summary>
public sealed record LigneCarnet(Affaire Affaire, Guid? PartenaireId, ValeurCarnet Valeur);

/// <summary>
/// Carnet de commandes (lot 10, décision D16), en HT : pour chaque affaire accrochée, commandé des pièces liées (net HT des devis validés des
/// projets, total HT des commandes de vente non annulées) moins livré (bons valorisés au prix du devis, lignes livrées des commandes), lus par
/// <see cref="PiecesAffaires"/> (mêmes règles que le statut : seules comptent les pièces du client et de la société de l'affaire, d'un projet
/// non supprimé). Une affaire accrochée sans pièce compte pour son CA estimé, « estimé, à relier ». Une affaire que ses pièces prouvent
/// entièrement livrée (concrétisée, D16) n'est plus au carnet. Cessions exclues (D18). Visibilité = reste à livrer ÷ CA commercial HT moyen des
/// trois derniers mois complets (lu par <see cref="ChiffreAffaires.LireAsync"/>, pour des chiffres égaux à ceux du lot 9a).
/// Construit à la demande par les points d'accès (le module est gelé).
/// </summary>
public class Carnet(CommercialDbContext db, PiecesAffaires pieces, IPartenairesLookup partenaires)
{
    /// <summary>Nombre de mois de la grille des prévisions : le mois en cours et les cinq suivants (règle d'Accroch').</summary>
    public const int MoisPrevus = 6;

    /// <summary>
    /// Valeur d'une affaire d'après la lecture de ses pièces. Liens retenus : ceux dont la pièce est du client et de la société de l'affaire.
    /// Projet : commandé = net HT du devis validé, livré = bons au prix du devis. Vente : chaque commande non annulée une seule fois (une
    /// commande issue d'un devis lié se lit aussi par le lien du devis). Sans commande retenue : CA estimé, livré nul.
    /// </summary>
    public static ValeurCarnet Valoriser(Affaire a, PiecesAffaires.Lecture? lecture)
    {
        decimal commande = 0, livre = 0;
        var compte = false;
        var vues = new HashSet<Guid>();
        foreach (var l in lecture?.Liens ?? [])
        {
            if (l.Etat != EtatsLien.Actif) continue;
            if (l.Lien.Type == TypesPiece.Projet)
            {
                if (l.Commande is null) continue;
                commande += l.Commande.NetHT;
                livre += l.Livraisons?.LivreHT ?? 0;
                compte = true;
                continue;
            }
            foreach (var c in l.CommandesVente)
            {
                if (c.Etat == "annule" || c.ClientId != lecture!.PartenaireId || c.Entite != a.Entite || !vues.Add(c.Id)) continue;
                commande += c.TotalHT;
                livre += c.LivreHT;
                compte = true;
            }
        }
        return compte ? new ValeurCarnet(OriginesCarnet.Pieces, commande, livre) : new ValeurCarnet(OriginesCarnet.Estime, a.CaEstime ?? 0, 0);
    }

    /// <summary>Vrai si les pièces liées prouvent l'affaire entièrement livrée (D16) : elle sort du carnet même si le recalcul n'est pas passé.</summary>
    public static bool EntierementLivree(PiecesAffaires.Lecture? lecture) => lecture is { Etat: { ALiens: true, Concretisee: true } };

    /// <summary>Mois de la grille : le mois de <paramref name="aujourdhui"/> et les cinq suivants.</summary>
    public static IReadOnlyList<(int Annee, int Mois)> Grille(DateOnly aujourdhui)
    {
        var debut = new DateOnly(aujourdhui.Year, aujourdhui.Month, 1);
        return Enumerable.Range(0, MoisPrevus).Select(k => debut.AddMonths(k)).Select(d => (d.Year, d.Month)).ToList();
    }

    /// <summary>Trois derniers mois complets avant le mois de <paramref name="aujourdhui"/> (dates incluses).</summary>
    public static (DateOnly Du, DateOnly Au) TroisDerniersMois(DateOnly aujourdhui)
    {
        var debutMois = new DateOnly(aujourdhui.Year, aujourdhui.Month, 1);
        return (debutMois.AddMonths(-3), debutMois.AddDays(-1));
    }

    /// <summary>Visibilité en mois : reste à livrer ÷ CA mensuel moyen des trois mois ; nulle sans CA (règle d'Accroch'). Arrondie au dixième.</summary>
    public static decimal? Visibilite(decimal reste, decimal caTroisMois) => caTroisMois <= 0 ? null : Math.Round(reste / (caTroisMois / 3), 1);

    /// <summary>
    /// Prévisions d'une affaire : montant de chaque mois de la grille, prévu au-delà de la grille, et non planifié (reste à livrer moins tout ce
    /// qui est prévu à partir du mois en cours, jamais négatif). Les prévisions des mois passés ne comptent plus.
    /// </summary>
    public static (decimal[] ParMois, decimal Apres, decimal NonPlanifie) Prevoir(decimal reste, IEnumerable<LivraisonPrevue> prevues,
        IReadOnlyList<(int Annee, int Mois)> grille)
    {
        var liste = prevues.ToList();
        var parMois = grille.Select(m => liste.Where(p => p.Annee == m.Annee && p.Mois == m.Mois).Sum(p => p.Montant)).ToArray();
        var dernier = grille[^1].Annee * 12 + grille[^1].Mois;
        var apres = liste.Where(p => p.Annee * 12 + p.Mois > dernier).Sum(p => p.Montant);
        return (parMois, apres, Math.Max(0, reste - parMois.Sum() - apres));
    }

    /// <summary>
    /// Lignes du carnet des affaires données (déjà filtrées sur le périmètre et le statut « accrochée ») : affaires entièrement livrées et
    /// clients « société du groupe » écartés. Lecture seule : le statut des affaires n'est pas recalculé ici (il l'est à l'ouverture et la nuit).
    /// </summary>
    public async Task<IReadOnlyList<LigneCarnet>> LireAsync(IReadOnlyList<Affaire> affaires, CancellationToken ct = default)
    {
        if (affaires.Count == 0) return [];
        var lectures = (await pieces.LireAsync(affaires, ct)).ToDictionary(l => l.Affaire.Id);
        var ficheIds = affaires.Select(a => a.FicheId).Distinct().ToList();
        var partenairesDesFiches = await db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.PartenaireId, ct);
        var ids = partenairesDesFiches.Values.OfType<Guid>().Distinct().ToList();
        HashSet<Guid> groupe = ids.Count == 0 ? [] : (await partenaires.FichesAsync(ids, ct)).Values.Where(f => f.EntiteGroupe is not null).Select(f => f.Id).ToHashSet();

        var lignes = new List<LigneCarnet>();
        foreach (var a in affaires)
        {
            var partenaire = partenairesDesFiches.GetValueOrDefault(a.FicheId);
            if (partenaire is { } p && groupe.Contains(p)) continue;
            var lecture = lectures.GetValueOrDefault(a.Id);
            if (EntierementLivree(lecture)) continue;
            lignes.Add(new LigneCarnet(a, partenaire, Valoriser(a, lecture)));
        }
        return lignes;
    }
}
