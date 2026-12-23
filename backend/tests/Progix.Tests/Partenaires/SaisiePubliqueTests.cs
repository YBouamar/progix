using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;

namespace Progix.Tests.Partenaires;

/// <summary>Formulaire public du lien de saisie (décidé le 2026-12-23) : lecture stricte, contrôle des champs, origine, adresse et limites.</summary>
public class SaisiePubliqueTests
{
    private static EnvoiPublic? Lire(string json) => SaisiePublique.Lire<EnvoiPublic>(Encoding.UTF8.GetBytes(json));
    private static Dictionary<string, string[]> Erreurs(InformationsRecues i) => SaisiePublique.Controler(i).Erreurs;
    private static readonly InformationsRecues Societe = new("morale", RaisonSociale: "Société Modèle");

    [Theory]
    [InlineData("""{"jeton":"x","informations":{"nature":"morale","exonereTva":true}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":"morale","type":"bet"}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":"morale","archive":true}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":"morale","attestationNumero":"1"}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":"morale","contacts":[]}}""")]
    [InlineData("""{"jeton":"x","informations":{"architecte":{"nom":"x","ice":"1"}}}""")]
    [InlineData("""{"jeton":"x","partenaireId":"00000000-0000-0000-0000-000000000000"}""")]
    [InlineData("""{"jeton":"x","informations":{"Nature":"morale"}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":12}}""")]
    [InlineData("""{"jeton":"x","informations":{"dateNaissance":"31/02/1980"}}""")]
    [InlineData("""{"jeton":"x","informations":{"nature":"\ud800"}}""")]
    [InlineData("""{"jeton":"x","informations":{"adresse":{"a":{"b":{"c":1}}}}}""")]
    [InlineData("""{"jeton":"x"} {"jeton":"y"}""")]
    [InlineData("[]")]
    [InlineData("")]
    [InlineData("null")]
    public void Tout_ce_qui_n_est_pas_prevu_est_refuse(string json) => Assert.Null(Lire(json));

    [Fact]
    public void Textes_nettoyes_sans_etre_interpretes()
    {
        var (i, e) = SaisiePublique.Controler(new("morale", RaisonSociale: "  <script>alert(1)</script>\u0000\u0007 \u202Egnirts\u200B ", Ice: " 001 234 567 000 089 ", Adresse: "1 rue X\r\n\tCasa", Rc: "=1+1", Cin: "ZZ1", Telephone: "+212 600-00.00 01"));
        Assert.Empty(e);
        Assert.Equal(("<script>alert(1)</script> gnirts", "001234567000089", "1 rue X Casa", "=1+1", null), (i.RaisonSociale, i.Ice, i.Adresse, i.Rc, i.Cin));
        var (p, _) = SaisiePublique.Controler(new("physique", NomFamille: "Modèle", Prenom: "Lina", Cin: " zz 123456 ", RaisonSociale: "abandonnée"));
        Assert.Equal(("ZZ123456", null), (p.Cin, p.RaisonSociale));
    }

    [Fact]
    public void Formats_et_longueurs_controles()
    {
        Assert.Contains("nature", Erreurs(new()));
        Assert.Contains("nature", Erreurs(new("autre", RaisonSociale: "x")));
        Assert.Contains("raisonSociale", Erreurs(new("morale", RaisonSociale: "\u0000\u200B ")));
        Assert.Equal(["nomFamille", "prenom"], Erreurs(new("physique")).Keys.Order());
        foreach (var ice in new[] { "12345", "00123456700008A", "٠٠١٢٣٤٥٦٧٠٠٠٠٨٩" }) Assert.Contains("ice", Erreurs(Societe with { Ice = ice }));
        foreach (var mail in new[] { "x", "x@y", "x@y.z\" onclick=", "a@b@c.ma", "javascript:alert(1)@x.ma" }) Assert.Contains("email", Erreurs(Societe with { Email = mail }));
        foreach (var tel in new[] { "123", "=cmd|'/c calc'!A0", "+++++++++", "06 00 00 00 01 poste 2" }) Assert.Contains("telephone", Erreurs(Societe with { Telephone = tel }));
        var physique = new InformationsRecues("physique", NomFamille: "Modèle", Prenom: "Lina");
        Assert.Contains("cin", Erreurs(physique with { Cin = "ZZ-12'" }));
        Assert.Contains("civilite", Erreurs(physique with { Civilite = "Dr" }));
        foreach (var d in new[] { new DateOnly(1850, 1, 1), new DateOnly(2999, 1, 1) }) Assert.Contains("dateNaissance", Erreurs(physique with { DateNaissance = d }));
        Assert.Contains("adresse", Erreurs(Societe with { Adresse = new string('x', 301) }));
        Assert.Contains("raisonSociale", Erreurs(Societe with { RaisonSociale = new string('x', 201) }));
        Assert.Equal(["architecte.nom", "laboratoire.email", "laboratoire.nom"], Erreurs(Societe with
        {
            Architecte = new(Telephone: "0600000001"), Laboratoire = new(Nom: new string('x', 201), Email: "x"), BureauEtudes = new("  "),
        }).Keys.Order());
        Assert.Empty(Erreurs(Societe with { Ice = "001234567000089", Email = "a.b@exemple.ma", Telephone = "0600000001", Architecte = new("Atelier") }));
    }

    [Fact]
    public void Jeton_de_32_octets_et_empreinte()
    {
        var jetons = Enumerable.Range(0, 200).Select(_ => DemandeInformations.NouveauJeton()).ToList();
        Assert.Equal(200, jetons.Distinct().Count());
        Assert.All(jetons, j => Assert.Matches("^[A-Za-z0-9_-]{43}$", j));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", DemandeInformations.EmpreinteDe("abc"));
    }

    [Theory]
    [InlineData("https://progix.example", "same-origin", null, true)]
    [InlineData("https://progix.example", null, null, true)]
    [InlineData("https://PROGIX.example:443", null, null, true)]
    [InlineData("https://autre.example", null, "autre.example", true)] // même hôte que la requête, adresse publique mal réglée
    [InlineData("https://autre.example", null, "progix.example", false)]
    [InlineData("https://progix.example.pirate.example", null, "progix.example", false)]
    [InlineData("http://progix.example", null, "x", false)]
    [InlineData("https://progix.example", "cross-site", null, false)]
    [InlineData("https://progix.example", "same-site", null, false)]
    [InlineData("null", null, null, false)]
    [InlineData("null", "same-origin", null, true)]
    [InlineData(null, null, null, false)]
    [InlineData(null, "none", null, false)]
    [InlineData("pas une adresse", null, null, false)]
    public void Origine_verifiee(string? origine, string? site, string? hoteTransmis, bool admis)
    {
        var h = new HeaderDictionary();
        if (origine is not null) h["Origin"] = origine;
        if (site is not null) h["Sec-Fetch-Site"] = site;
        if (hoteTransmis is not null) h["X-Forwarded-Host"] = hoteTransmis;
        Assert.Equal(admis, AccesPublic.MemeOrigine(h, "api:8080", "https://progix.example/"));
    }

    [Theory]
    [InlineData("172.18.0.4", "203.0.113.7, 172.18.0.5", "203.0.113.7")]              // Caddy puis web
    [InlineData("::ffff:172.18.0.4", "1.1.1.1, 203.0.113.7, ::ffff:172.18.0.5", "203.0.113.7")] // valeur inventée à gauche : ignorée
    [InlineData("203.0.113.9", "1.1.1.1", "203.0.113.9")]                             // appel direct : en-tête ignoré
    [InlineData("172.18.0.4", "10.0.0.8, 172.18.0.5", null)]
    [InlineData("172.18.0.4", "1.1.1.1, n'importe quoi", null)]
    [InlineData("172.18.0.4", "", null)]
    [InlineData("172.18.0.4", "[2001:db8::1]:443", "2001:db8::1")]
    [InlineData(null, "203.0.113.7", "203.0.113.7")]
    public void Adresse_du_visiteur(string? appelant, string transmises, string? attendue) =>
        Assert.Equal(attendue, AccesPublic.AdresseVisiteur(appelant is null ? null : IPAddress.Parse(appelant), [transmises])?.ToString());

    [Fact]
    public void Limites_par_adresse_puis_globale()
    {
        using var l = new LimitePublique(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["InformationsClient:LimiteParAdresse"] = "3", ["InformationsClient:LimiteGlobale"] = "8" }).Build());
        int Admis(string? ip, int n) => Enumerable.Range(0, n).Count(_ => l.Admet(ip is null ? null : IPAddress.Parse(ip)));
        // Une adresse bloquée n'épuise pas la limite globale ; tout un réseau IPv6 /64 compte pour une adresse.
        Assert.Equal(3, Admis("203.0.113.7", 50));
        Assert.Equal(3, Admis("2001:db8::1", 2) + Admis("2001:db8::2", 2));
        // Adresse inconnue : seule la limite globale s'applique, et elle finit par arrêter tout le monde.
        Assert.Equal(2, Admis(null, 5));
        Assert.Equal(0, Admis("203.0.113.8", 1));
    }
}
