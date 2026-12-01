using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Progix.Modules.Identity.Application;
using Progix.Modules.Identity.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Endpoints;

public record PersonneInput(string? Fonction, string? Prenom, string? Nom, string? Email);

/// <summary>
/// Ajout rapide d'un ingénieur ou d'un dessinateur (« technicien ») depuis la fiche du projet (décidé le 2026-12-01),
/// par l'administrateur et la direction, sans passer par la gestion complète des utilisateurs.
/// Comme pour un commercial ajouté de la même façon, le compte n'a pas de mot de passe connu : il ne se connecte
/// qu'après qu'un responsable des accès lui en a donné un.
/// </summary>
public static class PersonnelEndpoints
{
    /// <summary>Fonctions qu'on peut créer depuis la fiche du projet.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fonctions = new Dictionary<string, string>
    {
        [Roles.Ingenieur] = "ingénieur", [Roles.Dessinateur] = "dessinateur",
    };

    public static readonly string[] RolesAutorises = [Roles.Administrateur, .. Policies.RolesDirection];

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/personnel", async (PersonneInput input, UserManager<AppUser> users, ClaimsPrincipal user) =>
        {
            var fonction = input.Fonction?.Trim() ?? "";
            var prenom = input.Prenom?.Trim() ?? "";
            var nom = input.Nom?.Trim() ?? "";
            var email = input.Email?.Trim() ?? "";
            var e = new Dictionary<string, string[]>();
            if (!Fonctions.ContainsKey(fonction)) e["fonction"] = ["Seuls un ingénieur ou un dessinateur s'ajoutent ici."];
            if (Logins.Partie(prenom).Length == 0 || Logins.Partie(nom).Length == 0) e["nom"] = ["Le prénom et le nom sont obligatoires."];
            if (email.Length == 0 || !email.Contains('@')) e["email"] = ["Adresse email invalide."];
            if (e.Count > 0) return Results.ValidationProblem(e);
            if (await users.FindByEmailAsync(email) is not null) return Results.Conflict(new { message = "Un utilisateur porte déjà cette adresse email." });
            var login = await Logins.LibreAsync(users, Logins.Base(prenom, nom));
            var u = new AppUser { UserName = login, Email = email, FullName = $"{prenom} {nom}", EmailConfirmed = true };
            var cree = await users.CreateAsync(u, "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
            if (!cree.Succeeded) return Results.Conflict(new { message = "Création impossible : " + string.Join(" ", cree.Errors.Select(x => x.Description)) });
            await users.AddToRoleAsync(u, fonction);
            return Results.Ok(new { id = u.Id, nom = u.FullName, login, fonction });
        }).WithTags("Personnel").RequireAuthorization(p => p.RequireRole(RolesAutorises));
    }
}
