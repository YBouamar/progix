namespace Progix.Modules.Projets.Domain;

/// <summary>Orientation d'un tendon : suivant X, suivant Y ou incliné (INC, décidé le 2026-12-27).</summary>
public static class Orientations
{
    public const string X = "X", Y = "Y", Incline = "INC";

    /// <summary>Code de l'orientation saisie ou importée (« x », « inc », « incliné »...), null si elle est inconnue.</summary>
    public static string? Lire(string? s) => s?.Trim().ToUpperInvariant() switch
    {
        "X" => X, "Y" => Y, "INC" or "INCLINE" or "INCLINÉ" => Incline, _ => null,
    };

    /// <summary>Ordre d'affichage : X, Y, puis les inclinés.</summary>
    public static int Rang(string sens) => sens switch { X => 0, Y => 1, _ => 2 };
}
