using System.Net;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Tableau de bord commercial et rapport hebdomadaire (lot 9b) : chaque chiffre est égal à celui de l'écran qui le produit (CA et objectifs du
/// lot 9a, carnet et balance du lot 10, chiffres du menu), pour la direction comme pour le technico-commercial ; blocs rendus selon les droits ;
/// rapport à deux onglets réservé à la direction commerciale.
/// </summary>
public class CommercialTableauDeBordTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Tableau = "/api/commercial/tableau-de-bord";
    private static DateOnly J => Preparation.Aujourdhui;

    private sealed record Personne(Session Session, Guid Id);

    private async Task<Personne> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        return new Personne(s, (await s.GetOk("/api/auth/me")).Id());
    }

    /// <summary>Client tenu par le technico-commercial chez BECOMAR, projet de deux dalles lié à une affaire (accrochée), une dalle livrée et facturée.</summary>
    private async Task<Guid> JeuAsync(Personne tc)
    {
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, dalles: 2);
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{client}")).Id();
        await Dir.PostOk($"/api/commercial/fiches/{fiche}/affecter", new { entite = Entites.Bbr, commercialId = tc.Id, date = J.AddDays(-60) });
        var affaire = (await tc.Session.PostOk("/api/commercial/affaires", new
        {
            ficheId = fiche, entite = Entites.Bbr, projet = $"Résidence {Preparation.Lettres()}", source = "terrain", ville = "Casablanca", caEstime = 900_000m,
            produits = new[] { "post_tension" },
        })).Id();
        await tc.Session.PostOk($"/api/commercial/affaires/{affaire}/liens", new { type = TypesPiece.Projet, cibleId = p.Id() });
        var bl = await Prep.BonLivraisonAsync(p.Id(), [dalles[0]]);
        await Session.Verifier(await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()]), HttpStatusCode.OK, "facture");

        // Une affaire en cours avec une action dans trois jours.
        var enCours = (await tc.Session.PostOk("/api/commercial/affaires", new
        {
            ficheId = fiche, entite = Entites.Bbr, projet = $"Villa {Preparation.Lettres()}", source = "terrain", ville = "Rabat", caEstime = 150_000m, produits = new[] { "post_tension" },
        })).Id();
        await tc.Session.PutOk($"/api/commercial/affaires/{enCours}/prochaine-action", new { action = "Relancer le BET", date = J.AddDays(3) });
        return affaire;
    }

    private static decimal N(JsonNode? n) => n!.GetValue<decimal>();
    private static void Proche(decimal attendu, decimal lu, decimal tolerance = 0.05m) =>
        Assert.True(Math.Abs(attendu - lu) <= tolerance, $"attendu {attendu}, lu {lu}");

    /// <summary>Compare le tableau de bord de la personne aux écrans des lots 9a et 10 et aux chiffres du menu.</summary>
    private static async Task ComparerAsync(Session s, string? entite)
    {
        var q = entite is null ? "" : $"?entite={entite}";
        var et = entite is null ? "" : $"&entite={entite}";
        var t = await s.GetOk($"{Tableau}{q}");

        // CA du mois = /chiffre-affaires/realise ; CA de l'année et objectifs = /objectifs (lot 9a).
        var realise = await s.GetOk($"/api/commercial/chiffre-affaires/realise?annee={J.Year}&mois={J.Month}{et}");
        Assert.Equal(realise.Nombre("total"), t["chiffreAffaires"]!.Nombre("caMois"));
        var obj = await s.GetOk($"/api/commercial/objectifs?annee={J.Year}{et}");
        Assert.Equal(obj.Nombre("total"), t["chiffreAffaires"]!.Nombre("caAnnee"));
        var o = t["objectifs"]!;
        Assert.Equal(obj.Nombre("total"), o.Nombre("total"));
        Assert.Equal(obj.Nombre("horsEquipe"), o.Nombre("horsEquipe"));
        Assert.Equal(obj.Nombre("nonAffecte"), o.Nombre("nonAffecte"));
        foreach (var cle in new[] { "objectif", "realise", "caMois", "conversion" }) Assert.Equal(obj["equipe"]!.Nombre(cle), o["equipe"]!.Nombre(cle));
        Assert.Equal(obj["equipe"]!["gagnees"]!.GetValue<int>(), o["equipe"]!["gagnees"]!.GetValue<int>());
        Proche(obj["equipe"]!.Nombre("attendu"), o["equipe"]!.Nombre("attendu"));
        var commerciaux = obj["commerciaux"]!.AsArray();
        Assert.Equal(commerciaux.Count, o["commerciaux"]!.AsArray().Count);
        foreach (var n in o["commerciaux"]!.AsArray())
        {
            var c = n!;
            var lu = commerciaux.Single(x => x!["commercialId"]!.GetValue<Guid>() == c["commercialId"]!.GetValue<Guid>())!;
            Assert.Equal((lu.Nombre("realise"), lu.Nombre("objectif"), lu.Nombre("conversion"), lu.Nombre("caMois"), lu["prospectsConvertis"]!.GetValue<int>(), lu["enCours"]!.GetValue<int>()),
                (c.Nombre("realise"), c.Nombre("objectif"), c.Nombre("conversion"), c.Nombre("caMois"), c["prospectsConvertis"]!.GetValue<int>(), c["enCours"]!.GetValue<int>()));
            Proche(lu.Nombre("attendu"), c.Nombre("attendu"));
        }

        // Carnet = /carnet (lot 10).
        var carnet = await s.GetOk($"/api/commercial/carnet{q}");
        var tc = t["carnet"]!;
        foreach (var cle in new[] { "commande", "livre", "reste" }) Assert.Equal(carnet["totaux"]!.Nombre(cle), tc.Nombre(cle));
        Assert.Equal(carnet["totaux"]!["affaires"]!.GetValue<int>(), tc["affaires"]!.GetValue<int>());
        Assert.Equal(carnet["caTroisMois"]!.Nombre("montant"), tc["caTroisMois"]!.Nombre("montant"));
        Assert.Equal(carnet["visibilite"]?.GetValue<decimal>(), tc["visibilite"]?.GetValue<decimal>());
        Assert.Equal(carnet["totaux"]!["estimeARelier"]!.Nombre("montant"), tc["estimeARelier"]!.Nombre("montant"));

        // Créances = indicateurs de /recouvrement (lot 10).
        var rec = (await s.GetOk($"/api/commercial/recouvrement{q}"))["indicateurs"]!;
        var cr = t["creances"]!;
        foreach (var cle in new[] { "total", "plus60", "echu", "dontImpayes", "dontEffets", "impayesEnCours", "recouvre7j", "effetsRecus7j" })
            Assert.Equal(rec.Nombre(cle), cr.Nombre(cle));
        Assert.Equal(rec["plafondsDepasses"]!.GetValue<int>(), cr["plafondsDepasses"]!.GetValue<int>());
        Assert.Equal(cr.Nombre("total"), cr["tranches"]!.AsArray().Sum(x => x!.Nombre("montant")) + cr.Nombre("blNonFactures"));

        // Réclamations hors délai et validations : chiffres du menu (sans société choisie).
        if (entite is null)
        {
            var menu = await s.GetOk("/api/commercial/a-traiter");
            Assert.Equal(menu["cReclamations"]!.GetValue<int>(), t["reclamations"]!["horsDelai"]!.GetValue<int>());
            Assert.Equal(menu["cValidations"]!.GetValue<int>(), t["validations"]!["total"]!.GetValue<int>());
        }

        // Pipeline : colonnes de la liste des affaires.
        var colonnes = (await s.GetOk($"/api/commercial/affaires{q}"))["colonnes"]!.AsArray();
        foreach (var e in t["pipeline"]!["etapes"]!.AsArray())
        {
            var col = colonnes.Single(c => c!.Texte("statut") == e!.Texte("statut"))!;
            Assert.Equal((col["nombre"]!.GetValue<int>(), col.Nombre("caEstime")), (e!["nombre"]!.GetValue<int>(), e.Nombre("caEstime")));
        }
    }

    [FactIntegration]
    public async Task Les_chiffres_du_tableau_de_bord_sont_ceux_des_ecrans_pour_la_direction_et_le_technico_commercial()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        await JeuAsync(tc);
        await dcom.Session.PutOk("/api/commercial/objectifs", new { annee = J.Year, entite = Entites.Bbr, lignes = new[] { new { commercialId = tc.Id, montant = (decimal?)1_200_000m } } });

        await ComparerAsync(dcom.Session, null);
        await ComparerAsync(dcom.Session, Entites.Bbr);
        await ComparerAsync(dcom.Session, Entites.Apt);
        await ComparerAsync(tc.Session, null);

        // Vue du technico-commercial : ses chiffres seulement, son action à venir, pas de rapport.
        var t = await tc.Session.GetOk(Tableau);
        Assert.Equal("portefeuille", t.Texte("profil"));
        var moi = t["objectifs"]!["moi"]!;
        Assert.Equal(tc.Id, moi["commercialId"]!.GetValue<Guid>());
        Assert.Equal(1_200_000m, moi.Nombre("objectif"));
        Assert.True(moi.Nombre("realise") > 0);
        Assert.Contains(t["pipeline"]!["actions"]!.AsArray(), a => a!.Texte("prochaineAction") == "Relancer le BET" && !a!["enRetard"]!.GetValue<bool>());
        Assert.True(t["carnet"]!.Nombre("reste") > 0);
        Assert.True(t["creances"]!.Nombre("total") > 0);
        Assert.False(t["peutRapport"]!.GetValue<bool>());
        Assert.Equal("direction", (await dcom.Session.GetOk(Tableau)).Texte("profil"));
    }

    [FactIntegration]
    public async Task Les_blocs_suivent_les_droits_de_la_fonction()
    {
        // Secrétariat commercial : tableau et affaires en consultation, ni CA, ni objectifs, ni carnet, ni créances.
        var sec = await PersonneAsync(Roles.SecretariatCommercial);
        var t = await sec.Session.GetOk(Tableau);
        Assert.Null(t["chiffreAffaires"]);
        Assert.Null(t["objectifs"]);
        Assert.Null(t["carnet"]);
        Assert.Null(t["creances"]);
        Assert.NotNull(t["pipeline"]);
        Assert.NotNull(t["reclamations"]);
        // Comptabilité client : pas de tableau de bord commercial ; société inconnue refusée.
        var ccli = await PersonneAsync(Roles.ComptabiliteClient);
        Assert.Equal(HttpStatusCode.Forbidden, (await ccli.Session.GetAsync(Tableau)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Dir.GetAsync($"{Tableau}?entite=XYZ")).StatusCode);
    }

    [FactIntegration]
    public async Task Le_rapport_hebdomadaire_a_deux_onglets_et_les_totaux_des_ecrans()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        await JeuAsync(tc);

        var r = await dcom.Session.GetOk("/api/commercial/rapport?entite=BBR");
        var obj = await dcom.Session.GetOk($"/api/commercial/objectifs?annee={J.Year}&entite=BBR");
        var carnet = await dcom.Session.GetOk("/api/commercial/carnet?entite=BBR");
        var rec = await dcom.Session.GetOk("/api/commercial/recouvrement?entite=BBR");
        Assert.Equal(obj.Nombre("total"), r["chiffreAffaires"]!["total"]!.Nombre("cumulAnnee"));
        Assert.Equal(carnet["totaux"]!.Nombre("reste"), r["affaires"]!["total"]!.Nombre("carnet"));
        Assert.Equal(rec["indicateurs"]!.Nombre("total"), r["recouvrement"]!["total"]!.Nombre("total"));
        Assert.Equal(rec["indicateurs"]!.Nombre("plus60"), r["recouvrement"]!["total"]!.Nombre("plus60"));
        Assert.Equal(rec["indicateurs"]!.Nombre("recouvre7j"), r["recouvrement"]!["total"]!.Nombre("recouvreSemaine"));
        Assert.Equal(rec["indicateurs"]!.Nombre("impayesEnCours"), r["recouvrement"]!["total"]!.Nombre("impayes"));
        Assert.Contains(r["affairesEnCours"]!.AsArray(), a => a!["prochaineAction"]?.GetValue<string>() == "Relancer le BET");

        var x = await dcom.Session.GetAsync("/api/commercial/rapport.xlsx?entite=BBR");
        await Session.Verifier(x, HttpStatusCode.OK, "rapport Excel");
        Assert.Equal(r.Texte("nomFichier"), x.Content.Headers.ContentDisposition?.FileNameStar ?? x.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        using var wb = new XLWorkbook(new MemoryStream(await x.Content.ReadAsByteArrayAsync()));
        Assert.Equal(["Rapport global", "Affaires en cours"], wb.Worksheets.Select(w => w.Name).ToArray());
        Assert.Equal(r.Texte("titre"), wb.Worksheet("Rapport global").Cell(1, 1).GetString());
        Assert.Equal(r["affairesEnCours"]!.AsArray().Count + 1, wb.Worksheet("Affaires en cours").LastRowUsed()!.RowNumber());

        // Réservé à la direction commerciale : refusé au technico-commercial et au secrétariat.
        Assert.Equal(HttpStatusCode.Forbidden, (await tc.Session.GetAsync("/api/commercial/rapport.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await PersonneAsync(Roles.SecretariatCommercial)).Session.GetAsync("/api/commercial/rapport")).StatusCode);
    }
}
