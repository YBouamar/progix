using Progix.Modules.Commercial.Domain;

namespace Progix.Modules.Commercial.Application;

/// <summary>Ce que les statistiques lisent d'une affaire.</summary>
public sealed record AffaireStat(Guid CommercialId, string Statut, DateTime CreeLe, DateOnly? DebutEtude, DateOnly? DateOffre, DateOnly? DateCloture, string? MotifPerte);

/// <summary>Affaires gagnées (accrochées et concrétisées) et ratées, clôturées dans l'année.</summary>
public sealed record Conversion(int Gagnees, int Ratees)
{
    public int Cloturees => Gagnees + Ratees;
    /// <summary>Taux de conversion des affaires en % (gagnées ÷ clôturées), 0 sans affaire clôturée.</summary>
    public decimal Taux => Statistiques.Pourcentage(Gagnees, Cloturees);
}

/// <summary>Étape de l'entonnoir : nombre d'affaires qui l'ont atteinte, taux de passage depuis l'étape précédente, part des affaires créées.</summary>
public sealed record EtapeEntonnoir(string Code, string Libelle, int Nombre, decimal? Taux, decimal Part);

public sealed record MotifCompte(string Motif, int Nombre);

/// <summary>
/// Statistiques commerciales (lot 9a), formules d'Accroch' (src/lib/stats.ts) :
/// <list type="bullet">
/// <item>attendu à date = objectif annuel × part de l'année écoulée (année passée : tout ; année à venir : rien) ;</item>
/// <item>réalisation = CA depuis le 1er janvier ÷ attendu à date ;</item>
/// <item>taux de conversion des affaires = accrochées (et concrétisées) ÷ clôturées (accrochées, concrétisées, ratées), dont la clôture tombe dans
/// l'année ; libellé « Taux de conversion des affaires », distinct du taux de conversion des devis du négoce ;</item>
/// <item>entonnoir : affaires créées dans l'année ayant atteint chaque étape (une ratée compte jusqu'à l'étape que ses dates prouvent) ;</item>
/// <item>motifs de perte : affaires ratées clôturées dans l'année.</item>
/// </list>
/// </summary>
public static class Statistiques
{
    /// <summary>Étapes de l'entonnoir, dans l'ordre (« concrétisée » compte comme « accrochée »).</summary>
    public static readonly IReadOnlyList<(string Code, string Libelle)> Etapes =
    [
        (StatutsAffaire.Contact, "Contact"), (StatutsAffaire.EnEtude, "En étude"), (StatutsAffaire.DevisRemis, "Devis remis"),
        (StatutsAffaire.Negociation, "Négociation"), (StatutsAffaire.Accrochee, "Accrochée"),
    ];

    /// <summary>Pourcentage arrondi à une décimale ; 0 quand le dénominateur est nul.</summary>
    public static decimal Pourcentage(decimal valeur, decimal base_) => base_ == 0 ? 0 : Math.Round(valeur / base_ * 100, 1);

    /// <summary>Part de l'année écoulée à l'instant donné (UTC) : 1 pour une année passée, 0 pour une année à venir.</summary>
    public static decimal Prorata(int annee, DateTime maintenant)
    {
        if (annee < maintenant.Year) return 1;
        if (annee > maintenant.Year) return 0;
        var debut = new DateTime(annee, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var fin = debut.AddYears(1);
        return (decimal)((maintenant - debut).TotalSeconds / (fin - debut).TotalSeconds);
    }

    /// <summary>Attendu à date, arrondi au centime.</summary>
    public static decimal Attendu(decimal objectif, decimal prorata) => Math.Round(objectif * prorata, 2);

    /// <summary>Réalisation en % : réalisé ÷ attendu à date.</summary>
    public static decimal Realisation(decimal realise, decimal attendu) => Pourcentage(realise, attendu);

    public static Conversion ConversionDe(IEnumerable<AffaireStat> affaires, int annee)
    {
        var closes = affaires.Where(a => a.DateCloture?.Year == annee).ToList();
        return new Conversion(closes.Count(a => StatutsAffaire.Gagnes.Contains(a.Statut)), closes.Count(a => a.Statut == StatutsAffaire.Ratee));
    }

    /// <summary>Affaires en cours (contact à négociation), quelle que soit leur date.</summary>
    public static int EnCours(IEnumerable<AffaireStat> affaires) => affaires.Count(a => StatutsAffaire.Ouverts.Contains(a.Statut));

    private static int Rang(string statut) => statut switch
    {
        StatutsAffaire.Contact => 0, StatutsAffaire.EnEtude => 1, StatutsAffaire.DevisRemis => 2, StatutsAffaire.Negociation => 3,
        StatutsAffaire.Accrochee or StatutsAffaire.Concretisee => 4, _ => -1,
    };

    /// <summary>Vrai si l'affaire a atteint l'étape (rang 0 à 4). Une ratée : toujours le contact, l'étude si elle a un début d'étude ou une offre, le devis remis si elle a une offre.</summary>
    public static bool AAtteint(AffaireStat a, int etape)
    {
        if (a.Statut != StatutsAffaire.Ratee) return Rang(a.Statut) >= etape;
        return etape switch
        {
            0 => true,
            1 => a.DebutEtude is not null || a.DateOffre is not null,
            2 => a.DateOffre is not null,
            _ => false,
        };
    }

    public static IReadOnlyList<EtapeEntonnoir> Entonnoir(IEnumerable<AffaireStat> affaires, int annee)
    {
        var creees = affaires.Where(a => a.CreeLe.Year == annee).ToList();
        var nombres = Etapes.Select((_, i) => creees.Count(a => AAtteint(a, i))).ToList();
        return Etapes.Select((e, i) => new EtapeEntonnoir(e.Code, e.Libelle, nombres[i], i == 0 ? null : Pourcentage(nombres[i], nombres[i - 1]),
            Pourcentage(nombres[i], nombres[0]))).ToList();
    }

    /// <summary>Motifs des affaires ratées clôturées dans l'année, du plus fréquent au moins fréquent.</summary>
    public static IReadOnlyList<MotifCompte> Motifs(IEnumerable<AffaireStat> affaires, int annee) =>
        affaires.Where(a => a.Statut == StatutsAffaire.Ratee && a.DateCloture?.Year == annee && !string.IsNullOrEmpty(a.MotifPerte))
            .GroupBy(a => a.MotifPerte!).Select(g => new MotifCompte(g.Key, g.Count()))
            .OrderByDescending(m => m.Nombre).ThenBy(m => m.Motif).ToList();

    /// <summary>CA attribué par mois de l'année (12 valeurs).</summary>
    public static decimal[] Mensuel(IEnumerable<LigneAttribuee> lignes, int annee)
    {
        var mois = new decimal[12];
        foreach (var l in lignes.Where(l => l.Ligne.Date.Year == annee)) mois[l.Ligne.Date.Month - 1] += l.Montant;
        return mois;
    }
}
