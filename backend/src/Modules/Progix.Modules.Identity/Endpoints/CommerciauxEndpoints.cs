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
/// sans ouvrir la gestion complète des utilisateurs. La suppression est logique : le compte est marqué supprimé (date et auteur),
/// désactivé et retiré des listes et des choix ; les projets et devis qui le portent gardent son nom et leur lien.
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
            if (u is null || u.EstSupprime || !await users.IsInRoleAsync(u, Roles.AgentCommercial)) return Results.NotFound();
            var nom = input.Nom?.Trim() ?? "";
            if (nom.Length < 2 || nom.Length > 100) return Conflit("Le nom compte entre 2 et 100 caractères.");
            u.FullName = nom;
            u.IsActive = input.Actif;
            await users.UpdateAsync(u);
            return Results.Ok(await Liste(users, usages, true));
        });

        // Suppression logique : le compte est marqué supprimé (date et auteur), désactivé et retiré des listes. Possible même s'il porte des projets
        // ou des devis : ces pièces gardent son nom et leur lien.
        g.MapDelete("/{id:guid}", async (Guid id, UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages, ClaimsPrincipal user) =>
        {
            var u = await users.FindByIdAsync(id.ToString());
            if (u is null || u.EstSupprime || !await users.IsInRoleAsync(u, Roles.AgentCommercial)) return Results.NotFound();
            if (u.Id == user.UserId()) return Conflit("Vous ne pouvez pas supprimer votre propre compte.");
            Supprimer(u, user.UserId());
            var maj = await users.UpdateAsync(u);
            if (!maj.Succeeded) return Conflit("Suppression impossible : " + string.Join(" ", maj.Errors.Select(x => x.Description)));
            // Ses sessions en cours tombent aussitôt (le jeton est revérifié à chaque requête).
            await users.UpdateSecurityStampAsync(u);
            return Results.Ok(await Liste(users, usages, true));
        });
    }

    /// <summary>Marque le compte supprimé : date et auteur tracés, compte désactivé. Rien n'est effacé.</summary>
    internal static void Supprimer(AppUser u, Guid auteur)
    {
        u.SupprimeLe = DateTime.UtcNow;
        u.SupprimePar = auteur;
        u.IsActive = false;
    }

    internal static async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid id, IEnumerable<IUsagesCommercial> usages)
    {
        var liste = new List<UsageReferentiel>();
        foreach (var m in usages) liste.AddRange(await m.UsagesAsync(id));
        return liste;
    }

    private static async Task<object> Liste(UserManager<AppUser> users, IEnumerable<IUsagesCommercial> usages, bool modifiable)
    {
        var agents = (await users.GetUsersInRoleAsync(Roles.AgentCommercial)).Where(u => !u.EstSupprime).OrderByDescending(u => u.IsActive).ThenBy(u => u.FullName).ToList();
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
