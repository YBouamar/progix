using System.Globalization;

namespace Progix.SharedKernel;

/// <summary>
/// Montants au format français pour les messages de l'API (« 6 000,00 DH ») : virgule décimale, espaces insécables entre
/// les milliers et devant l'unité. Ne dépend ni de la culture du serveur ni de sa bibliothèque de cultures (recette AN-11).
/// </summary>
public static class FormatFr
{
    /// <summary>Espace insécable : un montant ne se coupe jamais en fin de ligne.</summary>
    public const string Espace = " ";

    private static readonly NumberFormatInfo Nombres = new()
    {
        NumberDecimalSeparator = ",", NumberGroupSeparator = Espace, NumberGroupSizes = [3], NegativeSign = "-",
    };

    /// <summary>Nombre à deux décimales : 6000 donne « 6 000,00 ».</summary>
    public static string Nombre(decimal v) => v.ToString("N2", Nombres);

    /// <summary>Montant en dirhams : 6000 donne « 6 000,00 DH ».</summary>
    public static string DH(decimal v) => Nombre(v) + Espace + "DH";
}
