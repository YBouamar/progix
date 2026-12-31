namespace Progix.Modules.Devis.Domain;

/// <summary>Une poutre d'une dalle, sur un projet Poutre Post-Tension (2026-12-31). La longueur est indicative : elle n'entre pas dans le prix.</summary>
public class PoutreLigne
{
    public string Nom { get; set; } = "";
    /// <summary>En mètres ; 0 : non renseignée.</summary>
    public decimal Longueur { get; set; }
    /// <summary>Poids des aciers, en kg.</summary>
    public decimal Poids { get; set; }
    /// <summary>Ancrages et gaine (m) par type.</summary>
    public List<SystemeLigne> Systemes { get; set; } = [];
    public decimal Prix { get; set; }
    /// <summary>Ce que donnait le fichier lu pour cette poutre, pour signaler une valeur changée à la main ; null : saisie seule.</summary>
    public PoutreLue? Lue { get; set; }
}

/// <summary>Valeurs d'un fichier lu (PTTotal aujourd'hui, une autre source demain) : la saisie reste séparée de la lecture.</summary>
public class PoutreLue
{
    public string Fichier { get; set; } = "";
    public decimal Poids { get; set; }
    public List<SystemeLigne> Systemes { get; set; } = [];
}

/// <summary>
/// Prix d'une poutre = (Σ ancrages × 100 × n + Σ gaine × tarif(n) + 1,05 × 12 × poids en kg) × coefficient, au centime.
/// tarif(n) = 3 × n DH/m, sauf 2,80 DH/m pour n = 1 (les dalles gardent 3). Une dalle vaut la somme de ses poutres.
/// </summary>
public static class Poutres
{
    public const decimal CoefficientParDefaut = 2.5m;

    public static decimal TarifGaine(int torons) => torons == 1 ? 2.80m : 3m * torons;

    public static decimal Prix(IReadOnlyList<SystemeLigne> systemes, decimal poids, decimal coefficient) =>
        Math.Round((systemes.Sum(s => s.Ancrages * 100m * s.Torons + s.Gaine * TarifGaine(s.Torons)) + 1.05m * 12m * poids) * coefficient, 2);

    /// <summary>Chiffre chaque poutre et renvoie le montant de la dalle.</summary>
    public static decimal Chiffrer(IReadOnlyList<PoutreLigne> poutres, decimal coefficient)
    {
        foreach (var p in poutres) p.Prix = Prix(p.Systemes, p.Poids, coefficient);
        return poutres.Sum(p => p.Prix);
    }

    public static List<SystemeLigne> Copier(IEnumerable<SystemeLigne> systemes) =>
        systemes.Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList();

    public static List<PoutreLigne> Copier(IEnumerable<PoutreLigne> poutres, bool avecLecture = true) =>
        poutres.Select(p => new PoutreLigne
        {
            Nom = p.Nom, Longueur = p.Longueur, Poids = p.Poids, Prix = p.Prix, Systemes = Copier(p.Systemes),
            Lue = avecLecture && p.Lue is { } l ? new PoutreLue { Fichier = l.Fichier, Poids = l.Poids, Systemes = Copier(l.Systemes) } : null,
        }).ToList();

    /// <summary>Saisie sans chiffrage : ni poids, ni ancrage, ni gaine.</summary>
    public static bool Vide(PoutreLigne p) => p.Poids == 0 && p.Systemes.All(s => s.Ancrages == 0 && s.Gaine == 0);
}
