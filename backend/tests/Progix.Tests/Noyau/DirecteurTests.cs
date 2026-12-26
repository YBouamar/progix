using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Décidé le 2026-12-22 : tout ce que fait une fonction, le directeur peut le faire aussi.</summary>
public class DirecteurTests
{
    private static ClaimsPrincipal Compte(string role) => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));

    /// <summary>Listes de rôles qui désignent des personnes à affecter ou à limiter, pas des droits d'agir.</summary>
    private static readonly string[] PasDesDroits = ["EtudeDalle.RolesIngenieur", "EtudeProjet.RolesIngenieur", "ExecutionDalle.RolesDessinateur", "ChantierDalle.RolesChef", "NotificationsEtapes.RolesAffectes", "PerimetreChantier.RolesLimites",
        "DevisEndpoints.RolesIngenieurs", "EquipeEndpoints.RolesIngenieurs", "EquipeEndpoints.RolesDessinateurs", "EquipeEndpoints.RolesChefsChantier", "ProjetsEndpoints.RolesCommerciaux"];

    [Fact]
    public void Le_directeur_passe_toutes_les_etapes_et_toutes_les_listes_de_roles()
    {
        var directeur = Compte(Roles.Directeur);
        Assert.All(Etapes.All, e => Assert.True(directeur.AUnRole(e.Roles), e.Label));
        Assert.True(directeur.AUnRole([Roles.GestionnaireStock]));
        // Rien ne change pour les autres.
        Assert.False(Compte(Roles.ChefProjet).AUnRole([Roles.GestionnaireStock]));
        Assert.True(Compte(Roles.Dessinateur).AUnRole(Etapes.Get(1).Roles));
        Assert.False(Compte(Roles.Dessinateur).AUnRole(Etapes.Get(2).Roles));
    }

    [Fact]
    public void Les_listes_de_roles_nommees_contiennent_le_directeur()
    {
        // Les politiques (RequireRole) lisent la liste telle quelle : le directeur doit y figurer.
        var assemblages = Directory.GetFiles(AppContext.BaseDirectory, "Progix.*.dll").Where(f => !Path.GetFileName(f).Contains("Tests")).Select(Assembly.LoadFrom).ToList();
        var listes = assemblages.SelectMany(a => a.GetTypes()).SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(string[]) && f.Name.StartsWith("Roles")).Select(f => (Nom: $"{t.Name}.{f.Name}", Roles: (string[])f.GetValue(null)!))).ToList();
        Assert.True(listes.Count > 20, $"{listes.Count} listes trouvées");
        var sans = listes.Where(l => !PasDesDroits.Contains(l.Nom) && !l.Roles.Contains(Roles.Directeur)).Select(l => l.Nom).ToList();
        // Les dessinateurs du bordereau ne sont qu'un complément de lecture, passé par AUnRole.
        Assert.Equal(["CourriersEndpoints.RolesDessinateurs"], sans);
    }

    [Fact]
    public void Aucun_controle_de_liste_ne_contourne_le_point_central()
    {
        var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Fichier())!, "..", "..", "..", "src"));
        var ecarts = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"\.Any\(\w+(\.\w+)*\.IsInRole\)")).Select(l => $"{Path.GetFileName(f)} : {l.Trim()}")).ToList();
        // Restent : le point central, l'ingénieur créateur d'un devis, les avis limités aux affectations, et « à faire » du tableau personnel.
        Assert.All(ecarts, e => Assert.True(e.StartsWith("Roles.cs") || e.StartsWith("DevisEndpoints.cs : var ingenieur") || e.StartsWith("ATraiterEndpoints.cs : if (NotificationsEtapes.RolesAffectes")
            || e.StartsWith("TableauDeBordEndpoints.cs : aFaire"), e));
    }

    private static string Fichier([CallerFilePath] string f = "") => f;
}
