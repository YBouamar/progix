using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Progix.IntegrationTests.Infrastructure;

/// <summary>Stockage S3 en mémoire, réduit aux appels de l'application, pour essayer un vrai dépôt et un vrai effacement.</summary>
public sealed class StockageSimule : IDisposable
{
    private readonly HttpListener _serveur = new();
    private readonly ConcurrentDictionary<string, byte[]> _morceaux = new();

    public ConcurrentDictionary<string, byte[]> Objets { get; } = new();
    public string Adresse { get; }

    public StockageSimule()
    {
        using (var libre = new TcpListener(IPAddress.Loopback, 0))
        {
            libre.Start();
            Adresse = $"http://127.0.0.1:{((IPEndPoint)libre.LocalEndpoint).Port}";
        }
        _serveur.Prefixes.Add(Adresse + "/");
        _serveur.Start();
        _ = Task.Run(async () =>
        {
            while (_serveur.IsListening)
            {
                try { await RepondreAsync(await _serveur.GetContextAsync()); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            }
        });
    }

    private async Task RepondreAsync(HttpListenerContext c)
    {
        var (q, r) = (c.Request, c.Response);
        var cle = q.Url!.AbsolutePath;
        var parametres = q.Url.Query;
        using var corps = new MemoryStream();
        await q.InputStream.CopyToAsync(corps);
        byte[] rendu = [];
        switch (q.HttpMethod)
        {
            case "POST" when parametres.Contains("uploads"):
                rendu = Encoding.UTF8.GetBytes("<InitiateMultipartUploadResult><Bucket>progix</Bucket><Key>k</Key><UploadId>envoi</UploadId></InitiateMultipartUploadResult>");
                break;
            case "PUT" when parametres.Contains("uploadId"):
                _morceaux[cle] = corps.ToArray();
                // Le client S3 compare l'étiquette à l'empreinte de ce qu'il a envoyé.
                r.Headers["ETag"] = $"\"{Convert.ToHexString(MD5.HashData(corps.ToArray())).ToLowerInvariant()}\"";
                break;
            case "POST":
                Objets[cle] = _morceaux[cle];
                rendu = Encoding.UTF8.GetBytes("<CompleteMultipartUploadResult><Key>k</Key><ETag>\"x\"</ETag></CompleteMultipartUploadResult>");
                break;
            case "DELETE":
                Objets.TryRemove(cle, out _);
                r.StatusCode = 204;
                break;
            case "GET" when Objets.TryGetValue(cle, out var objet):
                rendu = objet;
                break;
            case "GET" when cle.Trim('/').Contains('/'):
                r.StatusCode = 404;
                break;
            case "GET":
                rendu = Encoding.UTF8.GetBytes("<AccessControlPolicy/>");
                break;
        }
        if (rendu.Length > 0) await r.OutputStream.WriteAsync(rendu);
        r.Close();
    }

    public void Dispose() => _serveur.Close();
}
