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

public record PersonneInput(string? Fonction, string? Prenom, string? Nom, string? Email, string? MotDePasse = null);

/// <summary>
/// Ajout rapide d'un ingénieur ou d'un dessinateur (« technicien ») depuis la fiche du projet (décidé le 2026-12-01),
/// par l'administrateur et la direction, sans passer par la gestion complète des utilisateurs.
/// Comme pour un commercial ajouté de la même façon, le compte n'a pas de mot de passe connu : il ne se connecte
/// qu'après qu'un responsable des accès lui en a donné un.
/// Exception (2026-12-31) : un compte de dessinateur peut recevoir son mot de passe à la création, de la part de
/// <see cref="Policies.RolesCompteDessinateur"/>. Le dessinateur en chef ne crée que cela, mot de passe obligatoire,
/// et n'a aucun autre droit sur les comptes.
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
            var motDePasse = string.IsNullOrEmpty(input.MotDePasse) ? null : input.MotDePasse;
            // Le dessinateur en chef seul (ou une fonction créée sur la sienne) : un dessinateur, avec son mot de passe.
            var chefDeDessin = !user.AUnRole(RolesAutorises);
            if (chefDeDessin && fonction != Roles.Dessinateur) return Refus("Vous ne pouvez créer que des comptes de dessinateur.");
            if (motDePasse is not null && (fonction != Roles.Dessinateur || !user.AUnRole(Policies.RolesCompteDessinateur)))
                return Refus("Vous ne pouvez pas donner de mot de passe à ce compte.");
            var e = new Dictionary<string, string[]>();
            if (!Fonctions.ContainsKey(fonction)) e["fonction"] = ["Seuls un ingénieur ou un dessinateur s'ajoutent ici."];
            if (Logins.Partie(prenom).Length == 0 || Logins.Partie(nom).Length == 0) e["nom"] = ["Le prénom et le nom sont obligatoires."];
            if (email.Length == 0 || !email.Contains('@')) e["email"] = ["Adresse email invalide."];
            if (chefDeDessin && motDePasse is null) e["password"] = ["Le mot de passe est obligatoire."];
            if (e.Count > 0) return Results.ValidationProblem(e);
            if (await users.FindByEmailAsync(email) is not null) return Results.Conflict(new { message = "Un utilisateur porte déjà cette adresse email." });
            var login = await Logins.LibreAsync(users, Logins.Base(prenom, nom));
            var u = new AppUser { UserName = login, Email = email, FullName = $"{prenom} {nom}", EmailConfirmed = true };
            var cree = await users.CreateAsync(u, motDePasse ?? "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
            // Mêmes règles de mot de passe que la gestion des utilisateurs.
            if (!cree.Succeeded && cree.Errors.All(x => x.Code.StartsWith("Password")))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = cree.Errors.Select(x => x.Description).ToArray() });
            if (!cree.Succeeded) return Results.Conflict(new { message = "Création impossible : " + string.Join(" ", cree.Errors.Select(x => x.Description)) });
            await users.AddToRoleAsync(u, fonction);
            return Results.Ok(new { id = u.Id, nom = u.FullName, login, fonction });
        }).WithTags("Personnel").RequireAuthorization(p => p.RequireRole([.. RolesAutorises, .. Policies.RolesCompteDessinateur]));
    }

    private static IResult Refus(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);
}
