namespace Progix.Modules.Facturation.Domain;

/// <summary>
/// Numérotation manuelle des factures et avoirs (décision de Yassine du 2026-12-17) : une société réglée sur « Factures émises sans numéro »
/// (BECOMAR) émet ses factures et avoirs sans numéro, avec une référence interne ; le numéro définitif est ensuite SAISI par l'utilisateur,
/// car la société tient aussi une activité hors PROGIX et PROGIX ne voit pas la suite de ses numéros. Les autres sociétés gardent le compteur.
/// Règles sans base de données, testables.
/// </summary>
public static class NumerotationManuelle
{
    /// <summary>Longueur maximale d'un numéro (colonne Numero des factures et avoirs).</summary>
    public const int LongueurMax = 20;

    /// <summary>Préfixe réservé aux références internes données par PROGIX (SN-00001-2026, SN-AV-00001-2026) : un numéro saisi ne le prend pas.</summary>
    public const string PrefixeReserve = "SN-";

    /// <summary>La société numérote à la main (option « Factures émises sans numéro » cochée dans sa fiche).</summary>
    public static bool Applicable(ParametresEntite? societe) => societe?.FacturesSansNumero == true;

    /// <summary>Numéro saisi, débarrassé des espaces autour.</summary>
    public static string Normaliser(string? saisi) => (saisi ?? "").Trim();

    /// <summary>Message de refus de la saisie, ou null si le numéro est recevable (l'unicité se contrôle à part, en base).</summary>
    /// <param name="piece">« la facture » ou « l'avoir », pour le message.</param>
    public static string? Verifier(string? saisi, string piece = "la facture")
    {
        var n = Normaliser(saisi);
        if (n.Length == 0) return $"Saisissez le numéro de {piece}.";
        if (n.Length > LongueurMax) return $"Le numéro compte au plus {LongueurMax} caractères.";
        if (n.Any(char.IsControl)) return "Le numéro contient un caractère non autorisé.";
        if (n.StartsWith(PrefixeReserve, StringComparison.OrdinalIgnoreCase))
            return $"Le préfixe « {PrefixeReserve} » est réservé aux références internes de PROGIX : saisissez le numéro définitif.";
        return null;
    }

    /// <summary>Deux numéros sont les mêmes sans tenir compte de la casse ni des espaces autour.</summary>
    public static bool Meme(string? a, string? b) => string.Equals(Normaliser(a), Normaliser(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Le numéro est déjà porté par une pièce du même type de la société (numéro ou référence interne).</summary>
    public static bool DejaUtilise(string numero, IEnumerable<string?> existants) => existants.Any(x => Meme(x, numero));

    /// <summary>Message de refus quand le numéro est déjà utilisé.</summary>
    public static string MessageDoublon(string numero, string piece = "facture") =>
        $"Le numéro {Normaliser(numero)} est déjà utilisé par une autre {piece} de cette société.";

    /// <summary>Clé du compteur des références internes des avoirs sans numéro, par société et par an.</summary>
    public static string CleAvoir(string entite, int annee) => $"avoir-sn:{entite}:{annee}";

    /// <summary>Référence interne d'un avoir émis sans numéro : SN-AV-XXXXX-AAAA.</summary>
    public static string ReferenceAvoir(int annee, int n) => $"SN-AV-{n:00000}-{annee}";
}

/// <summary>
/// Surface facturée par défaut d'une dalle livrée (décision de Yassine du 2026-12-17) : celle du bon de livraison, c'est-à-dire la surface d'exécution
/// (commandes usine non annulées, celle de la dalle à défaut). Un bon émis avant cette règle n'a pas de surface d'exécution : sa surface imprimée vaut.
/// L'écart avec la surface de la dalle (celle du devis au chiffrage) reste affiché à la facturation et se corrige par un réajustement.
/// </summary>
public static class SurfaceFacturation
{
    public static decimal ParDefaut(LigneLivraison l) => l.SurfaceAffichee;

    /// <summary>Surface du bon moins surface de la dalle : positive si l'exécution dépasse la dalle.</summary>
    public static decimal EcartDalle(LigneLivraison l) => ParDefaut(l) - l.Surface;
}
