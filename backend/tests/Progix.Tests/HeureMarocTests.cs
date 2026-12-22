using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Progix.SharedKernel;

namespace Progix.Tests;

/// <summary>Heure légale du Maroc : GMT+1 jusqu'au 20 septembre 2026, GMT depuis (décret n° 2.26.530).</summary>
public class HeureMarocTests
{
    private static DateTime Utc(int mois, int jour, int heure, int minute = 0) => new(2026, mois, jour, heure, minute, 0, DateTimeKind.Utc);

    [Fact]
    public void L_heure_suit_la_regle_en_vigueur_a_la_date_de_l_instant()
    {
        Assert.Equal(new DateTime(2026, 9, 10, 15, 0, 0), HeureMaroc.Locale(Utc(9, 10, 14)));
        Assert.Equal(new DateTime(2026, 12, 22, 14, 0, 0), HeureMaroc.Locale(Utc(12, 22, 14)));
    }

    [Fact]
    public void Entre_23_heures_et_minuit_on_reste_le_meme_jour()
    {
        Assert.Equal(new DateOnly(2026, 12, 22), HeureMaroc.Jour(Utc(12, 22, 23, 30)));
        // Avant le changement d'heure, 23 h 30 en temps universel était déjà le lendemain au Maroc.
        Assert.Equal(new DateOnly(2026, 9, 11), HeureMaroc.Jour(Utc(9, 10, 23, 30)));
        Assert.Equal(Utc(12, 22, 0), HeureMaroc.DebutUtc(new DateOnly(2026, 12, 22)));
        Assert.Equal(Utc(9, 9, 23), HeureMaroc.DebutUtc(new DateOnly(2026, 9, 10)));
    }

    /// <summary>Aucun calcul d'heure à la main dans l'application : tout passe par HeureMaroc.</summary>
    [Fact]
    public void Aucune_heure_ajoutee_a_la_main()
    {
        var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Fichier())!, "..", "..", "src"));
        var sep = Path.DirectorySeparatorChar;
        var ecarts = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}Migrations{sep}"))
            .SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"\.AddHours\(-?1\)|FromDateTime\(DateTime\.(UtcNow|Now|Today)\)|DateTime\.(Now|Today)\b")).Select(l => $"{Path.GetFileName(f)} : {l.Trim()}"));
        Assert.Empty(ecarts);
    }

    private static string Fichier([CallerFilePath] string f = "") => f;
}
