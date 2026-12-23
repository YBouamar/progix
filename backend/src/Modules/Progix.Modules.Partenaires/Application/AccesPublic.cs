using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Progix.Modules.Partenaires.Application;

/// <summary>Contrôles d'une requête anonyme avant toute lecture de son contenu : origine de la page, adresse du visiteur, limites.</summary>
public static class AccesPublic
{
    /// <summary>
    /// La requête vient-elle de la page de PROGIX ? L'en-tête Origin, posé par le navigateur, doit être l'adresse publique ou celle de la
    /// requête elle-même. S'il manque ou vaut « null », seul un navigateur qui déclare la même origine (Sec-Fetch-Site) passe.
    /// </summary>
    public static bool MemeOrigine(IHeaderDictionary entetes, string? hote, string? adressePublique)
    {
        var site = entetes["Sec-Fetch-Site"].ToString();
        if (site.Length > 0 && site != "same-origin") return false;
        var origine = entetes.Origin.ToString();
        if (origine.Length == 0 || origine == "null") return site == "same-origin";
        if (!Uri.TryCreate(origine, UriKind.Absolute, out var o) || o.Scheme is not ("http" or "https")) return false;
        if (Uri.TryCreate(adressePublique, UriKind.Absolute, out var p) && Uri.Compare(o, p, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0) return true;
        // Le relais web transmet l'hôte demandé par le navigateur ; une autre page ne peut pas le choisir.
        var demande = entetes["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
        return string.Equals(o.Authority, demande.Length > 0 ? demande : hote, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Adresse du visiteur. X-Forwarded-For n'est lu que si l'appel vient du réseau interne, et de droite à gauche : chaque relais ajoute à droite
    /// l'adresse qu'il a vue, donc une valeur inventée par le visiteur reste à gauche et n'est jamais prise. Null si elle reste inconnue.
    /// </summary>
    public static IPAddress? AdresseVisiteur(IPAddress? appelant, IEnumerable<string?> transmises)
    {
        if (appelant is not null && !Interne(Simple(appelant))) return Simple(appelant);
        foreach (var valeur in string.Join(',', transmises).Split(',').Reverse().Select(v => v.Trim()).Where(v => v.Length > 0))
        {
            if (!IPAddress.TryParse(valeur, out var a) && !(IPEndPoint.TryParse(valeur, out var e) && (a = e.Address) is not null)) return null;
            if (!Interne(Simple(a!))) return Simple(a!);
        }
        return null;
    }

    private static IPAddress Simple(IPAddress a) => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

    private static bool Interne(IPAddress a)
    {
        if (IPAddress.IsLoopback(a)) return true;
        if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal;
        var o = a.GetAddressBytes();
        return o[0] == 10 || (o[0] == 172 && o[1] is >= 16 and <= 31) || (o[0] == 192 && o[1] == 168) || (o[0] == 169 && o[1] == 254);
    }

    /// <summary>Un abonné IPv6 dispose de tout un réseau /64 : la limite porte sur ce réseau.</summary>
    internal static string Cle(IPAddress a) => a.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(a.GetAddressBytes().AsSpan(0, 8)) : a.ToString();
}

/// <summary>
/// Limite des appels anonymes, commune aux deux points d'accès : par adresse, puis globale (l'API tourne en une seule instance). Une adresse
/// qui a dépassé sa limite ne consomme plus la limite globale.
/// </summary>
public sealed class LimitePublique : IDisposable
{
    public static readonly TimeSpan Fenetre = TimeSpan.FromMinutes(10);

    private readonly PartitionedRateLimiter<string> parAdresse;
    private readonly RateLimiter globale;

    public LimitePublique(IConfiguration config)
    {
        var adresse = config.GetValue("InformationsClient:LimiteParAdresse", 30);
        FixedWindowRateLimiterOptions Options(int n) => new() { PermitLimit = n, Window = Fenetre, QueueLimit = 0 };
        parAdresse = PartitionedRateLimiter.Create<string, string>(cle => RateLimitPartition.GetFixedWindowLimiter(cle, _ => Options(adresse)));
        globale = new FixedWindowRateLimiter(Options(config.GetValue("InformationsClient:LimiteGlobale", 300)));
    }

    public bool Admet(IPAddress? visiteur)
    {
        if (visiteur is not null)
        {
            using var a = parAdresse.AttemptAcquire(AccesPublic.Cle(visiteur));
            if (!a.IsAcquired) return false;
        }
        using var g = globale.AttemptAcquire();
        return g.IsAcquired;
    }

    public void Dispose() { parAdresse.Dispose(); globale.Dispose(); }
}
