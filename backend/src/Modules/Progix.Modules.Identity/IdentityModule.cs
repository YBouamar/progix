using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Progix.Modules.Identity.Application;
using Progix.Modules.Identity.Domain;
using Progix.Modules.Identity.Endpoints;
using Progix.Modules.Identity.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Identity;

public class IdentityModule : IModule
{
    public string Name => "Identity";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IdentityModuleDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", IdentityModuleDbContext.Schema)));

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                // Règle en service en production : ni majuscule ni symbole exigés.
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<AppRole>()
            .AddErrorDescriber<ErreursIdentite>()
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));
        services.AddScoped<TokenService>();
        services.AddScoped<IUtilisateursLookup, UtilisateursLookup>();
        services.AddMemoryCache();
        services.AddScoped<HabilitationsService>();

        var jwt = configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        if (jwt.Key.Length < 32)
            throw new InvalidOperationException("Jwt:Key doit contenir au moins 32 caractères.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = System.Security.Claims.ClaimTypes.Name,
                    RoleClaimType = System.Security.Claims.ClaimTypes.Role,
                };
                // Le jeton voyage dans un cookie HttpOnly, jamais accessible au JavaScript du navigateur.
                o.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (string.IsNullOrEmpty(context.Token) && context.Request.Cookies.TryGetValue(JwtOptions.CookieName, out var cookie))
                            context.Token = cookie;
                        return Task.CompletedTask;
                    },
                    // Un compte désactivé, ou dont le rôle a changé, perd sa session tout de suite, sans attendre l'expiration du jeton.
                    OnTokenValidated = async context =>
                    {
                        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<AppUser>>();
                        var id = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                        var user = id is null ? null : await users.FindByIdAsync(id);
                        if (user is null || !user.IsActive) { context.Fail("Compte désactivé."); return; }
                        var role = (await users.GetRolesAsync(user)).FirstOrDefault();
                        if (role is null || !context.Principal!.IsInRole(role)) { context.Fail("Le rôle du compte a changé : reconnectez-vous."); return; }
                        // La fonction de la personne et ses droits.
                        var fonctions = await context.HttpContext.RequestServices.GetRequiredService<HabilitationsService>().FonctionsAsync();
                        var identite = (System.Security.Claims.ClaimsIdentity)context.Principal.Identity!;
                        identite.AddClaim(new System.Security.Claims.Claim(Habilitations.ClaimFonction, role));
                        fonctions.TryGetValue(role, out var f);
                        // Fonctions dynamiques : les droits de la fonction voyagent avec la personne pour les contrôles par fonctionnalité.
                        if (f is not null) identite.AddClaims(Droits.Revendications(f.Profil));
                        // Personne d'une seule société : ses projets, documents et stocks sont limités à elle.
                        if (user.Entite is { } entite) identite.AddClaim(new System.Security.Claims.Claim(Droits.ClaimEntite, entite));
                    },
                };
            });

        // Les accès se contrôlent par fonctionnalité (ControleDroits et Exige) : plus de politique par rôle.
        services.AddAuthorization();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        AuthEndpoints.Map(app);
        FonctionsEndpoints.Map(app);
        CommerciauxEndpoints.Map(app);
        PersonnelEndpoints.Map(app);
    }

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct) => IdentitySeeder.SeedAsync(services, ct);
}
