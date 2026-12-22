using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Décidé le 2026-12-22 : tout ce que fait une fonction, le directeur peut le faire aussi, par son accès complet.</summary>
public class DirecteurTests
{
    private static ClaimsPrincipal Personne(string role) => new(new ClaimsIdentity(Droits.Revendications(Droits.Origine(role)).Append(new Claim(ClaimTypes.Role, role)), "test"));

    [Fact]
    public void Le_directeur_a_le_plus_haut_niveau_de_chaque_fonctionnalite_et_toutes_les_etapes()
    {
        var directeur = Personne(Roles.Directeur);
        Assert.All(Droits.Catalogue, f => Assert.True(directeur.Peut(f.Code, f.Maximum), f.Label));
        Assert.All(Droits.Catalogue, f => Assert.All(Roles.All, r => Assert.True(directeur.Niveau(f.Code) >= Personne(r.Code).Niveau(f.Code), $"{f.Label} : {r.Label}")));
        Assert.All(Etapes.All, e => Assert.True(directeur.Peut(Droits.Etape(e.Numero)), e.Label));
        Assert.False(directeur.SeulementAffectations());
    }

    [Fact]
    public void Aucun_controle_n_exclut_l_acces_complet_ni_ne_teste_une_fonction_en_dur()
    {
        var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Fichier())!, "..", "..", "..", "src"));
        var ecarts = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"&&\s*!\s*\w+\.AAccesComplet\(\)|\.IsInRole\(")).Select(l => $"{Path.GetFileName(f)} : {l.Trim()}")).ToList();
        // Restent : le contrôle du jeton, le périmètre « seulement ses affectations » (dont l'accès complet sort), et la protection des comptes de directeur.
        Assert.All(ecarts, e => Assert.True(e.StartsWith("IdentityModule.cs") || e.StartsWith("Droits.cs") || e.StartsWith("AuthEndpoints.cs") || e.StartsWith("FonctionsEndpoints.cs"), e));
    }

    private static string Fichier([CallerFilePath] string f = "") => f;
}
