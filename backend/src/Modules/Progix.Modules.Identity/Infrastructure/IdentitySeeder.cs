using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Progix.Modules.Identity.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Infrastructure;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<IdentityModuleDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Progix.Identity");
        await db.Database.MigrateAsync(ct);

        // Fonctions d'origine : créées à la première installation seulement. Elles se renomment, se règlent ou se suppriment
        // ensuite dans l'écran « Fonctions et droits », sans être recréées ni remises à zéro au démarrage.
        var roleManager = sp.GetRequiredService<RoleManager<AppRole>>();
        var userManager = sp.GetRequiredService<UserManager<AppUser>>();
        if (!await db.Roles.AnyAsync(ct))
            foreach (var def in Roles.Proposees)
                await roleManager.CreateAsync(new AppRole { Name = def.Code, Label = def.Label, VoitMontants = def.VoitMontants });
        else
        {
            // Fonctions d'origine apparues avec une version du catalogue : ajoutées une seule fois, quand la base passe à cette version.
            var versionBase = await db.Roles.MaxAsync(r => r.VersionDroits, ct);
            foreach (var def in Roles.Proposees.Where(d => Droits.FonctionsAjoutees.TryGetValue(d.Code, out var v) && versionBase < v))
                if (!await roleManager.RoleExistsAsync(def.Code))
                    await roleManager.CreateAsync(new AppRole { Name = def.Code, Label = def.Label, VoitMontants = def.VoitMontants });
            // Fonctions retirées (agent commercial, décision D6 du 2026-12-13) : au passage à la version 9, leurs comptes passent
            // à la fonction qui les remplace, puis la fonction vide est supprimée. Une seule fois : la version de la base avance ensuite.
            if (versionBase < 9)
                await RetirerFonctionsAsync(db, roleManager, userManager, logger, ct);
        }

        await DroitsFonctions.InitialiserAsync(db, ct);

        var config = sp.GetRequiredService<IConfiguration>();
        // Reprise des comptes créés quand l'adresse email servait d'identifiant : ils reçoivent un identifiant prénom.nom.
        foreach (var ancien in await userManager.Users.Where(u => u.UserName!.Contains("@")).ToListAsync(ct))
        {
            var racine = string.Join('.', ancien.UserName!.Split('@')[0].Split('.').Select(Application.Logins.Partie).Where(x => x.Length > 0));
            await userManager.SetUserNameAsync(ancien, await Application.Logins.LibreAsync(userManager, racine.Length == 0 ? "utilisateur" : racine));
        }
        var adminEmail = config["Seed:AdminEmail"] ?? "directeur@progix.local";
        var adminPassword = config["Seed:AdminPassword"] ?? "Progix#2026";
        // Le premier directeur se connecte toujours avec l'identifiant « directeur », quelle que soit son adresse.
        await EnsureUserAsync(userManager, logger, "Directeur PROGIX", adminEmail, adminPassword, Roles.Directeur, "directeur");

        if (config.GetValue("Seed:DemoUsers", false))
        {
            // Un compte de démonstration par rôle, pour tester l'adaptation de l'interface.
            foreach (var def in Roles.All.Where(r => r.Code != Roles.Directeur))
            {
                // Une fonction d'origine supprimée n'a plus de compte de démonstration.
                if (!await roleManager.RoleExistsAsync(def.Code)) continue;
                var email = def.Code.Replace('_', '.') + "@progix.local";
                await EnsureUserAsync(userManager, logger, def.Label + " (démo)", email, adminPassword, def.Code);
            }
        }
    }

    /// <summary>Comptes d'une fonction retirée reportés sur sa remplaçante ; la fonction retirée, vidée, est supprimée avec ses droits.</summary>
    private static async Task RetirerFonctionsAsync(IdentityModuleDbContext db, RoleManager<AppRole> roles, UserManager<AppUser> users, ILogger logger, CancellationToken ct)
    {
        foreach (var (ancienne, nouvelle) in Roles.Remplacements)
        {
            var role = await roles.FindByNameAsync(ancienne);
            if (role is null || !await roles.RoleExistsAsync(nouvelle)) continue;
            foreach (var u in await users.GetUsersInRoleAsync(ancienne))
            {
                await users.RemoveFromRoleAsync(u, ancienne);
                await users.AddToRoleAsync(u, nouvelle);
                logger.LogInformation("Compte {Login} : fonction {Ancienne} remplacée par {Nouvelle}.", u.UserName, ancienne, nouvelle);
            }
            if (await db.UserRoles.AnyAsync(x => x.RoleId == role.Id, ct)) continue;
            db.Droits.RemoveRange(await db.Droits.Where(d => d.RoleId == role.Id).ToListAsync(ct));
            db.Habilitations.RemoveRange(await db.Habilitations.Where(h => h.RoleId == role.Id).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            await roles.DeleteAsync(role);
            logger.LogInformation("Fonction retirée supprimée : {Ancienne}.", ancienne);
        }
    }

    private static async Task EnsureUserAsync(UserManager<AppUser> users, ILogger logger, string fullName, string email, string password, string role, string? login = null)
    {
        if (await users.FindByEmailAsync(email) is not null) return;
        // Identifiant de connexion : la partie de l'adresse avant l'arobase (directeur, chef.projet...).
        if (login is not null && await users.FindByNameAsync(login) is not null) return;
        var user = new AppUser { UserName = login ?? email.Split('@')[0].ToLowerInvariant(), Email = email, FullName = fullName, EmailConfirmed = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            logger.LogError("Création du compte {Email} impossible : {Errors}", email, string.Join(", ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRoleAsync(user, role);
        logger.LogInformation("Compte créé : {Email} ({Role})", email, role);
    }
}
