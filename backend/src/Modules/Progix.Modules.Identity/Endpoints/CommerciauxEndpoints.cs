using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Identity.Application;
using Progix.Modules.Identity.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Endpoints;

public record CommercialInput(string? Prenom, string? Nom, string? Email);
public record CommercialMajInput(string? Nom, bool Actif);

/// <summary>
/// Commerciaux proposés sur la fiche d'un projet : les utilisateurs de fonction « agent commercial ».
/// Écrire (créer, renommer, désactiver, supprimer) demande le niveau « écriture » du module Commerciaux (contrôlé pour toute la route par les habilitations),
/// sans ouvrir la gestion complète des utilisateurs. Un commercial qui porte des projets ou des devis ne se supprime pas :
/// il se désactive, et ces pièces gardent son nom.
/// </summary>
public static class CommerciauxEndpoints
{
    private static IResult Conflit(string message) => Results.Conflict(new { message });

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commerciaux").WithTags("Commerciaux").RequireAuthorization();

        g.MapGet("/", async (UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages, IHabilitations habilitations, ClaimsPrincipal user) =>
            Results.Ok(await Liste(users, usages, await habilitations.NiveauAsync(user, Habilitations.Commerciaux) >= Habilitations.Ecriture)));

        // Le nouveau commercial n'a pas de mot de passe connu : il ne peut se connecter qu'après qu'un responsable des accès lui en donne un.
        g.MapPost("/", async (CommercialInput input, UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages) =>
        {
            var prenom = input.Prenom?.Trim() ?? "";
            var nom = input.Nom?.Trim() ?? "";
            var email = input.Email?.Trim() ?? "";
            var e = new Dictionary<string, string[]>();
            if (Logins.Partie(prenom).Length == 0 || Logins.Partie(nom).Length == 0) e["nom"] = ["Le prénom et le nom sont obligatoires."];
            if (email.Length == 0 || !email.Contains('@')) e["email"] = ["Adresse email invalide."];
            if (e.Count > 0) return Results.ValidationProblem(e);
            if (await users.FindByEmailAsync(email) is not null) return Conflit("Un utilisateur porte déjà cette adresse email.");
            var login = await Logins.LibreAsync(users, Logins.Base(prenom, nom));
            var u = new AppUser { UserName = login, Email = email, FullName = $"{prenom} {nom}", EmailConfirmed = true };
            var cree = await users.CreateAsync(u, MotDePasseInconnu());
            if (!cree.Succeeded) return Conflit("Création impossible : " + string.Join(" ", cree.Errors.Select(x => x.Description)));
            await users.AddToRoleAsync(u, Roles.AgentCommercial);
            return Results.Ok(await Liste(users, usages, true));
        });

        g.MapPut("/{id:guid}", async (Guid id, CommercialMajInput input, UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages) =>
        {
            var u = await users.FindByIdAsync(id.ToString());
            if (u is null || !await users.IsInRoleAsync(u, Roles.AgentCommercial)) return Results.NotFound();
            var nom = input.Nom?.Trim() ?? "";
            if (nom.Length < 2 || nom.Length > 100) return Conflit("Le nom compte entre 2 et 100 caractères.");
            u.FullName = nom;
            u.IsActive = input.Actif;
            await users.UpdateAsync(u);
            return Results.Ok(await Liste(users, usages, true));
        });

        // Suppression : refusée tant que le commercial porte des projets ou des devis (on le désactive alors).
        g.MapDelete("/{id:guid}", async (Guid id, UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages, ClaimsPrincipal user) =>
        {
            var u = await users.FindByIdAsync(id.ToString());
            if (u is null || !await users.IsInRoleAsync(u, Roles.AgentCommercial)) return Results.NotFound();
            if (u.Id == user.UserId()) return Conflit("Vous ne pouvez pas supprimer votre propre compte.");
            var utilises = await UsagesAsync(id, usages);
            if (utilises.Count > 0) return Conflit(MessageRefus(u.FullName, utilises));
            var supprime = await users.DeleteAsync(u);
            if (!supprime.Succeeded) return Conflit("Suppression impossible : " + string.Join(" ", supprime.Errors.Select(x => x.Description)));
            return Results.Ok(await Liste(users, usages, true));
        });
    }

    /// <summary>Message de refus : ce qui retient le commercial, et la solution (le désactiver).</summary>
    internal static string MessageRefus(string nom, IReadOnlyList<UsageReferentiel> usages) =>
        $"{nom} est utilisé par {string.Join(", ", usages.Select(u => $"{u.Nombre} {u.Libelle}"))} : il ne peut pas être supprimé. Désactivez-le (« Retirer ») : il ne sera plus proposé dans les listes et ces pièces gardent son nom.";

    internal static async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid id, IEnumerable<IUsagesCommercial> usages)
    {
        var liste = new List<UsageReferentiel>();
        foreach (var m in usages) liste.AddRange(await m.UsagesAsync(id));
        return liste;
    }

    private static async Task<object> Liste(UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages, bool modifiable)
    {
        var agents = (await users.GetUsersInRoleAsync(Roles.AgentCommercial)).OrderByDescending(u => u.IsActive).ThenBy(u => u.FullName).ToList();
        var lignes = new List<object>();
        foreach (var u in agents)
        {
            var utilises = await UsagesAsync(u.Id, usages);
            lignes.Add(new { id = u.Id, nom = u.FullName, actif = u.IsActive, usages = utilises.Sum(x => x.Nombre), detail = string.Join(", ", utilises.Select(x => $"{x.Nombre} {x.Libelle}")) });
        }
        return new { modifiable, commerciaux = lignes };
    }

    /// <summary>Mot de passe aléatoire jamais communiqué : le compte reste sans connexion possible jusqu'à une réinitialisation.</summary>
    private static string MotDePasseInconnu() => "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
