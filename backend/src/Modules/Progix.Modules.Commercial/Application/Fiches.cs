using Progix.Modules.Commercial.Domain;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Fiche commerciale d'un partenaire déjà présent dans PROGIX (service transverse) : créée à la première utilisation (réclamation, affaire,
/// portefeuille), sans reprise massive. Même règle que le rattachement du lot 5 (<see cref="Rattachement.FichePourPartenaireAsync"/>) :
/// cliente si le partenaire est d'un type client ou déjà facturé (D3, BUSINESS_RULES 14), prospect sinon ; aucune fiche pour une société du groupe.
/// </summary>
public class Fiches(Rattachement rattachement)
{
    /// <summary>Fiche du partenaire, créée si besoin ; null si le partenaire n'existe pas ou est une société du groupe.</summary>
    public async Task<FicheCommerciale?> PourPartenaireAsync(Guid partenaireId, CancellationToken ct = default) =>
        (await rattachement.FichePourPartenaireAsync(partenaireId, ct)).Fiche;

    /// <summary>Nom normalisé pour le contrôle des doublons : sans accents, casse ni ponctuation.</summary>
    public static string Cle(string nom)
    {
        var d = nom.Normalize(System.Text.NormalizationForm.FormD);
        var s = new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return string.Join(' ', new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
