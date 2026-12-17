using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Domain;

/// <summary>Règles de calcul des états de synthèse, sans base de données (testables).</summary>
public static class Calculs
{
    public static decimal EnDecimal(object? v) => v switch
    {
        decimal d => d,
        int i => i,
        long l => l,
        double x => (decimal)x,
        _ => 0,
    };

    /// <summary>Retard en jours d'une pièce échue (0 si l'échéance n'est pas passée ou absente).</summary>
    public static int Retard(DateOnly? echeance, DateOnly jour) => echeance is { } e && e < jour ? jour.DayNumber - e.DayNumber : 0;

    /// <summary>Âge en jours d'une pièce depuis sa date (jamais négatif).</summary>
    public static int Age(DateOnly date, DateOnly jour) => Math.Max(0, jour.DayNumber - date.DayNumber);

    /// <summary>Reste dû d'un projet : commandé (TTC des devis validés) moins avoirs moins encaissé (BUSINESS_RULES 9).</summary>
    public static decimal ResteDu(decimal commandeTtc, decimal avoirsTtc, decimal encaisse) => commandeTtc - avoirsTtc - encaisse;

    /// <summary>Statut d'une facture, comme la liste des factures : annulée, payée, en retard, partielle ou impayée.</summary>
    public static string Statut(FactureSynthese f, DateOnly jour) =>
        f.Annulee ? "Annulée" : f.Reste <= 0 ? "Payée" : f.Echeance < jour ? "En retard" : f.Regle > 0 ? "Partielle" : "Impayée";

    /// <summary>
    /// Factures non réglées : non annulées, au reste positif (effets non échus compris, ils restent dus jusqu'à leur échéance).
    /// <paramref name="choix"/> : « echues » (échéance passée), « non_echues », ou null pour toutes.
    /// </summary>
    public static IReadOnlyList<FactureSynthese> NonReglees(IEnumerable<FactureSynthese> factures, DateOnly jour, string? choix = null) =>
        factures.Where(f => !f.Annulee && f.Reste > 0)
            .Where(f => choix switch { "echues" => Retard(f.Echeance, jour) > 0, "non_echues" => Retard(f.Echeance, jour) == 0, _ => true })
            .OrderBy(f => f.Echeance).ThenBy(f => f.Numero).ToList();

    /// <summary>Bons livrés non facturés : bons sans facture (un avoir total libère les bons de la facture annulée).</summary>
    public static IReadOnlyList<BonSynthese> LivresNonFactures(IEnumerable<BonSynthese> bons) =>
        bons.Where(b => b.FactureId is null).OrderBy(b => b.Date).ThenBy(b => b.Numero).ToList();

    /// <summary>
    /// Projet non livré : il a des dalles commandées (devis validés) qui ne sont sur aucun bon de livraison. Null pour un projet sans commande
    /// ou entièrement livré. Le reste à livrer HT est le commandé HT moins le livré HT, jamais négatif.
    /// </summary>
    public static NonLivre? NonLivre(CommandeProjet? commande, IEnumerable<BonSynthese> bons)
    {
        if (commande is null || commande.DallesCommandees.Count == 0) return null;
        var liste = bons.ToList();
        var livrees = liste.SelectMany(b => b.Dalles).ToHashSet();
        var restantes = commande.DallesCommandees.Count(d => !livrees.Contains(d));
        if (restantes == 0) return null;
        var livre = liste.Sum(b => b.MontantHT);
        return new NonLivre(commande.DallesCommandees.Count, commande.DallesCommandees.Count - restantes, restantes, commande.NetHT, livre, Math.Max(0, commande.NetHT - livre));
    }

    /// <summary>
    /// Taux de transformation des devis en pour cent : devis validés sur devis remis au client (envoyés, expirés, validés ou rejetés) ;
    /// un brouillon et une version remplacée ne comptent pas. Null sans devis remis.
    /// </summary>
    public static decimal? TauxTransformation(IEnumerable<string> etats)
    {
        var remis = etats.Where(e => e is "envoye" or "expire" or "valide" or "annule").ToList();
        return remis.Count == 0 ? null : Math.Round(remis.Count(e => e == "valide") * 100m / remis.Count, 1);
    }

    /// <summary>Avancement en pour cent : étapes faites sur étapes à faire, toutes dalles confondues ; null sans dalle.</summary>
    public static decimal? Avancement(IEnumerable<DalleSynthese> dalles)
    {
        var liste = dalles.ToList();
        var total = liste.Sum(z => z.EtapesTotal);
        return total == 0 ? null : Math.Round(liste.Sum(z => Math.Min(z.EtapesFaites, z.EtapesTotal)) * 100m / total, 1);
    }

    /// <summary>Tranches de la balance âgée (âge depuis la date de facture), les mêmes que la balance du recouvrement de la refonte.</summary>
    public static readonly IReadOnlyList<(string Cle, string Libelle, int De)> Tranches =
    [
        ("t0", "Moins de 20 j", 0), ("t20", "20 à 40 j", 20), ("t40", "40 à 60 j", 40), ("t60", "60 à 90 j", 60),
        ("t90", "90 à 120 j", 90), ("t120", "120 à 180 j", 120), ("t180", "Plus de 180 j", 180),
    ];

    /// <summary>Rang de la tranche d'un âge en jours : chaque tranche commence à sa borne incluse.</summary>
    public static int Tranche(int jours)
    {
        for (var i = Tranches.Count - 1; i > 0; i--)
            if (jours >= Tranches[i].De) return i;
        return 0;
    }
}

/// <summary>Dalles d'un projet non livré et montants HT.</summary>
public sealed record NonLivre(int DallesCommandees, int DallesLivrees, int DallesRestantes, decimal CommandeHT, decimal LivreHT, decimal ResteHT);
