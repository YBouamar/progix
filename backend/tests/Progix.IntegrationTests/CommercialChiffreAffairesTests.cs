using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// CA commercial HT, objectifs et statistiques (lot 9a) : attribution D2 (affaire, projet, titulaire à la date, « Non affecté ») avec une somme par
/// commercial égale au total, net HT et avoir à sa date, chiffres du technico-commercial, objectifs par société (D7), CA prévu et suivi par région,
/// import unique du CA historique (D9), CA sur cinq ans et son export, taux de conversion, entonnoir et motifs de perte.
/// </summary>
public class CommercialChiffreAffairesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Ca = "/api/commercial/chiffre-affaires";
    private const string Objectifs = "/api/commercial/objectifs";
    private static DateOnly J => Preparation.Aujourdhui;

    private sealed record Personne(Session Session, Guid Id, string Nom);

    private async Task<Personne> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        var moi = await s.GetOk("/api/auth/me");
        return new Personne(s, moi.Id(), moi.Texte("fullName"));
    }

    private async Task<T> AvecAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>Fiche du client, tenue par le commercial chez BECOMAR depuis la date donnée.</summary>
    private async Task<Guid> FicheAsync(Guid partenaireId, Guid commercialId, DateOnly depuis)
    {
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{partenaireId}")).Id();
        await Dir.PostOk($"/api/commercial/fiches/{fiche}/affecter", new { entite = Entites.Bbr, commercialId, date = depuis });
        return fiche;
    }

    private static JsonArray Tableau(JsonNode n, string cle) => n[cle]!.AsArray();

    [FactIntegration]
    public async Task Le_CA_du_mois_est_attribue_selon_D2_et_la_somme_par_commercial_retombe_sur_le_total()
    {
        var tc1 = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var tc2 = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);

        // Client A : aucun commercial sur le projet, titulaire tc1 depuis 30 jours ; avoir partiel de 100 HT aujourd'hui.
        var clientA = await Prep.ClientAsync();
        await FicheAsync(clientA, tc1.Id, J.AddDays(-30));
        var fA = await Prep.FactureAsync(Entites.Bbr, clientA);
        await Dir.PostOk($"/api/factures/{fA.Id()}/avoirs", new { total = false, montantHT = 100m, dateAvoir = J, motif = "Remise commerciale" });

        // Client B : projet lié à une affaire de tc2 (le lien aligne le commercial du projet).
        var clientB = await Prep.ClientAsync();
        var ficheB = await FicheAsync(clientB, tc2.Id, J.AddDays(-30));
        var (pB, _, dallesB) = await Prep.ProjetLivrableAsync(Entites.Bbr, clientB);
        var affaire = (await tc2.Session.PostOk("/api/commercial/affaires", new
        {
            ficheId = ficheB, entite = Entites.Bbr, projet = "Résidence Anfa", source = "terrain", ville = "Casablanca", caEstime = 500_000m, produits = new[] { "post_tension" },
        })).Id();
        await tc2.Session.PostOk($"/api/commercial/affaires/{affaire}/liens", new { type = TypesPiece.Projet, cibleId = pB.Id() });
        var blB = await Prep.BonLivraisonAsync(pB.Id(), dallesB);
        var rB = await Prep.CreerFactureAsync(Dir, pB.Id(), [blB.Id()]);
        await Session.Verifier(rB, HttpStatusCode.OK, "facture du client B");
        var fB = JsonNode.Parse(await rB.Content.ReadAsStringAsync())!;

        // Client D : pas de fiche, commercial tc2 sur le projet. Client C : ni fiche ni commercial, « Non affecté ».
        var clientD = await Prep.ClientAsync();
        var (pD, _, dallesD) = await Prep.ProjetLivrableAsync(Entites.Bbr, clientD);
        await AvecAsync(sp => sp.GetRequiredService<IProjetsStatut>().DefinirCommercialAsync(pD.Id(), tc2.Id, tc2.Nom));
        var blD = await Prep.BonLivraisonAsync(pD.Id(), dallesD);
        await Session.Verifier(await Prep.CreerFactureAsync(Dir, pD.Id(), [blD.Id()]), HttpStatusCode.OK, "facture du client D");
        var clientC = await Prep.ClientAsync();
        await Prep.FactureAsync(Entites.Bbr, clientC);

        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        var r = await dcom.Session.GetOk($"{Ca}/realise?annee={J.Year}&mois={J.Month}&entite=BBR");
        var pieces = Tableau(r, "pieces");
        var total = r.Nombre("total");
        // Critère du lot : somme par commercial (avec « Non affecté ») = total = somme des pièces = somme des décades.
        Assert.Equal(total, Tableau(r, "parCommercial").Sum(x => x!.Nombre("montant")));
        Assert.Equal(total, pieces.Sum(x => x!.Nombre("montantHT")));
        Assert.Equal(total, r["decades"]!.AsArray().Sum(x => x!.GetValue<decimal>()));
        Assert.Equal(total, Tableau(r, "parActivite").Sum(x => x!.Nombre("montant")));
        Assert.Contains(Tableau(r, "parCommercial"), x => x!["commercialId"] is null && x.Texte("nom") == "Non affecté");

        JsonNode Piece(Guid client, string type) => pieces.Single(x => x!["partenaireId"]!.GetValue<Guid>() == client && x.Texte("type") == type)!;
        // Net HT, avoir à sa date en négatif, chacun attribué.
        Assert.Equal(fA.Nombre("netHT"), Piece(clientA, "facture").Nombre("montantHT"));
        Assert.Equal(-100m, Piece(clientA, "avoir").Nombre("montantHT"));
        Assert.Equal(("titulaire", tc1.Id), (Piece(clientA, "facture").Texte("origine"), Piece(clientA, "facture")["commercialId"]!.GetValue<Guid>()));
        Assert.Equal(("titulaire", tc1.Id), (Piece(clientA, "avoir").Texte("origine"), Piece(clientA, "avoir")["commercialId"]!.GetValue<Guid>()));
        Assert.Equal(("affaire", tc2.Id), (Piece(clientB, "facture").Texte("origine"), Piece(clientB, "facture")["commercialId"]!.GetValue<Guid>()));
        Assert.Equal(affaire, Piece(clientB, "facture")["affaireId"]!.GetValue<Guid>());
        Assert.Equal(fB.Nombre("netHT"), Piece(clientB, "facture").Nombre("montantHT"));
        Assert.Equal(("projet", tc2.Id), (Piece(clientD, "facture").Texte("origine"), Piece(clientD, "facture")["commercialId"]!.GetValue<Guid>()));
        Assert.Equal("non_affecte", Piece(clientC, "facture").Texte("origine"));
        Assert.Null(Piece(clientC, "facture")["commercialId"]);

        // Le technico-commercial ne voit que son CA, rien de l'autre ; pas de vue par région.
        var siens = await tc1.Session.GetOk($"{Ca}/realise?annee={J.Year}&mois={J.Month}");
        Assert.All(Tableau(siens, "pieces"), x => Assert.Equal(tc1.Id, x!["commercialId"]!.GetValue<Guid>()));
        Assert.Equal(fA.Nombre("netHT") - 100m, siens.Nombre("total"));
        Assert.Equal(HttpStatusCode.Forbidden, (await tc1.Session.GetAsync($"{Ca}/suivi")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tc1.Session.GetAsync($"{Ca}/previsions")).StatusCode);
        // Société APT : rien de ces factures BECOMAR.
        var apt = await dcom.Session.GetOk($"{Ca}/realise?annee={J.Year}&mois={J.Month}&entite=APT");
        Assert.DoesNotContain(Tableau(apt, "pieces"), x => x!["partenaireId"]!.GetValue<Guid>() == clientA);

        // Objectifs (D7) : fixés par société par le directeur commercial ; réalisé = CA attribué.
        await dcom.Session.PutOk(Objectifs, new { annee = J.Year, entite = Entites.Bbr, lignes = new[] { new { commercialId = tc1.Id, montant = (decimal?)1_200_000m } } });
        var obj = await dcom.Session.GetOk($"{Objectifs}?annee={J.Year}&entite=BBR&commercialId={tc1.Id}");
        var st = Tableau(obj, "commerciaux").Single(x => x!["commercialId"]!.GetValue<Guid>() == tc1.Id)!;
        Assert.Equal(1_200_000m, st.Nombre("objectif"));
        Assert.Equal(fA.Nombre("netHT") - 100m, st.Nombre("realise"));
        Assert.True(st.Nombre("attendu") > 0 && st.Nombre("attendu") <= 1_200_000m);
        Assert.Equal(obj.Nombre("total"), obj["equipe"]!.Nombre("realise") + obj.Nombre("horsEquipe"));
        Assert.Equal(fA.Nombre("netHT") - 100m, obj["detail"]!["mensuel"]!.AsArray()[J.Month - 1]!.GetValue<decimal>());
        // « Mes objectifs » : le technico-commercial ne voit que lui, et ne fixe rien.
        var miens = await tc1.Session.GetOk(Objectifs);
        Assert.Equal(tc1.Id, Assert.Single(Tableau(miens, "commerciaux"))!["commercialId"]!.GetValue<Guid>());
        Assert.False(miens["peutModifier"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await tc1.Session.PutAsync(Objectifs, new { annee = J.Year, entite = "BBR", lignes = Array.Empty<object>() })).StatusCode);
    }

    [FactIntegration]
    public async Task Un_objectif_se_fixe_par_societe_pour_un_commercial_qui_peut_la_servir()
    {
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        var tcApt = await PersonneAsync(Roles.TechnicoCommercial, Entites.Apt);
        var refus = await dcom.Session.PutAsync(Objectifs, new { annee = J.Year, entite = "BBR", lignes = new[] { new { commercialId = tcApt.Id, montant = (decimal?)100m } } });
        await Session.Verifier(refus, HttpStatusCode.Conflict, "objectif chez l'autre société");
        await Session.Verifier(await dcom.Session.PutAsync(Objectifs, new { annee = J.Year, entite = (string?)null, lignes = Array.Empty<object>() }), HttpStatusCode.Conflict, "sans société");
        await Session.Verifier(await dcom.Session.PutAsync(Objectifs, new { annee = J.Year, entite = "APT", lignes = new[] { new { commercialId = tcApt.Id, montant = (decimal?)-5m } } }),
            HttpStatusCode.Conflict, "objectif négatif");

        await dcom.Session.PutOk(Objectifs, new { annee = J.Year, entite = "APT", lignes = new[] { new { commercialId = tcApt.Id, montant = (decimal?)800_000m } } });
        await dcom.Session.PutOk(Objectifs, new { annee = J.Year, entite = "APT", lignes = new[] { new { commercialId = tcApt.Id, montant = (decimal?)900_000m } } });
        var obj = await dcom.Session.GetOk($"{Objectifs}?annee={J.Year}&entite=APT");
        Assert.Equal(900_000m, Tableau(obj, "commerciaux").Single(x => x!["commercialId"]!.GetValue<Guid>() == tcApt.Id)!.Nombre("objectif"));
        // Montant vidé : l'objectif est retiré.
        var vide = await dcom.Session.PutOk(Objectifs, new { annee = J.Year, entite = "APT", lignes = new[] { new { commercialId = tcApt.Id, montant = (decimal?)null } } });
        Assert.Equal(1, vide["retires"]!.GetValue<int>());
        Assert.Equal(0, await AvecAsync(sp => sp.GetRequiredService<CommercialDbContext>().Objectifs.CountAsync(o => o.CommercialId == tcApt.Id)));
    }

    [FactIntegration]
    public async Task Taux_de_conversion_entonnoir_et_motifs_de_perte_suivent_les_affaires_du_commercial()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var fiche = await FicheAsync(await Prep.ClientAsync(), tc.Id, J);
        async Task<Guid> AffaireAsync() => (await tc.Session.PostOk("/api/commercial/affaires", new
        {
            ficheId = fiche, entite = Entites.Bbr, projet = $"Projet {Preparation.Lettres()}", source = "terrain", ville = "Rabat", caEstime = 100_000m, produits = new[] { "post_tension" },
        })).Id();
        var gagnee = await AffaireAsync();
        await tc.Session.PostOk($"/api/commercial/affaires/{gagnee}/statut", new { statut = "en_etude" });
        await tc.Session.PostOk($"/api/commercial/affaires/{gagnee}/statut", new { statut = "accrochee" });
        var ratee = await AffaireAsync();
        await tc.Session.PostOk($"/api/commercial/affaires/{ratee}/statut", new { statut = "devis_remis" });
        await tc.Session.PostOk($"/api/commercial/affaires/{ratee}/perte", new { motif = "prix" });
        await AffaireAsync(); // en cours

        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        await dcom.Session.PutOk(Objectifs, new { annee = J.Year, entite = "BBR", lignes = new[] { new { commercialId = tc.Id, montant = (decimal?)500_000m } } });
        var obj = await dcom.Session.GetOk($"{Objectifs}?annee={J.Year}&entite=BBR&commercialId={tc.Id}");
        var st = Tableau(obj, "commerciaux").Single(x => x!["commercialId"]!.GetValue<Guid>() == tc.Id)!;
        Assert.Equal((1, 1, 2, 50m, 1), (st["gagnees"]!.GetValue<int>(), st["ratees"]!.GetValue<int>(), st["cloturees"]!.GetValue<int>(), st.Nombre("conversion"), st["enCours"]!.GetValue<int>()));
        var detail = obj["detail"]!;
        Assert.Equal(tc.Id, detail["commercialId"]!.GetValue<Guid>());
        // Entonnoir : 3 contacts, 2 en étude (la ratée a une offre), 2 devis remis, 1 négociation et 1 accrochée.
        Assert.Equal([3, 2, 2, 1, 1], detail["entonnoir"]!.AsArray().Select(x => x!["nombre"]!.GetValue<int>()).ToArray());
        var motif = Assert.Single(detail["motifs"]!.AsArray())!;
        Assert.Equal(("prix", 1), (motif.Texte("motif"), motif["nombre"]!.GetValue<int>()));
    }

    [FactIntegration]
    public async Task Le_CA_prevu_par_region_se_compare_au_realise_dans_le_suivi()
    {
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var client = await Prep.ClientAsync();
        var fiche = await FicheAsync(client, tc.Id, J.AddDays(-5));
        var region = await AvecAsync(async sp =>
        {
            var db = sp.GetRequiredService<CommercialDbContext>();
            var reg = new RegionCommerciale { Nom = $"Région {Preparation.Lettres()}", Ordre = 900 };
            db.Regions.Add(reg);
            (await db.Conditions.SingleAsync(c => c.FicheId == fiche && c.Entite == Entites.Bbr)).RegionId = reg.Id;
            await db.SaveChangesAsync();
            return reg.Id;
        });
        var f = await Prep.FactureAsync(Entites.Bbr, client);
        var decade = J.Day <= 10 ? 1 : J.Day <= 20 ? 2 : 3;

        await Session.Verifier(await dcom.Session.PutAsync($"{Ca}/previsions", new { annee = J.Year, mois = J.Month, entite = "BBR", lignes = new[] { new { regionId = region, decade, montant = (decimal?)-1m } } }),
            HttpStatusCode.Conflict, "prévision négative");
        await Session.Verifier(await tc.Session.PutAsync($"{Ca}/previsions", new { annee = J.Year, mois = J.Month, entite = "BBR", lignes = Array.Empty<object>() }),
            HttpStatusCode.Forbidden, "prévision par un technico-commercial");
        await dcom.Session.PutOk($"{Ca}/previsions", new { annee = J.Year, mois = J.Month, entite = "BBR", lignes = new[] { new { regionId = region, decade, montant = (decimal?)f.Nombre("netHT") * 2 } } });

        var prev = await dcom.Session.GetOk($"{Ca}/previsions?annee={J.Year}&mois={J.Month}&entite=BBR");
        Assert.True(prev["modifiable"]!.GetValue<bool>());
        Assert.Equal(f.Nombre("netHT") * 2, Tableau(prev, "regions").Single(x => x!.Id() == region)!["decades"]!.AsArray()[decade - 1]!.GetValue<decimal>());

        var suivi = await dcom.Session.GetOk($"{Ca}/suivi?annee={J.Year}&mois={J.Month}&entite=BBR");
        var ligne = Tableau(suivi, "lignes").Single(x => x!["regionId"]?.GetValue<Guid>() == region)!;
        var cellule = ligne["cellules"]!.AsArray()[decade - 1]!;
        Assert.Equal((f.Nombre("netHT"), f.Nombre("netHT") * 2, -50m), (cellule.Nombre("reel"), cellule.Nombre("prevu"), cellule.Nombre("ecart")));
        var totalSuivi = Tableau(suivi, "lignes").Single(x => x!["total"]!.GetValue<bool>())!["cellules"]!.AsArray()[3]!.Nombre("reel");
        var realise = await dcom.Session.GetOk($"{Ca}/realise?annee={J.Year}&mois={J.Month}&entite=BBR");
        Assert.Equal(realise.Nombre("total"), totalSuivi);
    }

    [FactIntegration]
    public async Task Le_CA_historique_s_importe_une_fois_et_s_ajoute_au_CA_par_client_sur_cinq_ans()
    {
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        var nom = $"Historique {Preparation.Lettres()} SARL";
        var client = await Prep.ClientAsync(nom);
        await FicheAsync(client, (await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr)).Id, J);
        var a1 = J.Year - 2;
        var a2 = J.Year - 1;
        var csv = $"Code client;Client;CA {a1};CA {a2}\r\n;{nom};1 250 000,50;980000\r\nX9;Inconnu {Preparation.Lettres()} SA;100;\r\n;{nom.ToUpperInvariant()};abc;\r\n";

        async Task<JsonNode> ImporterAsync(bool confirmer, bool remplacer = false, string contenu = "")
        {
            using var corps = new MultipartFormDataContent();
            var fichier = new ByteArrayContent(Encoding.UTF8.GetBytes(contenu.Length > 0 ? contenu : csv));
            fichier.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
            corps.Add(fichier, "fichier", "ca-historique.csv");
            corps.Add(new StringContent("BBR"), "entite");
            corps.Add(new StringContent(confirmer ? "true" : "false"), "confirmer");
            corps.Add(new StringContent(remplacer ? "true" : "false"), "remplacer");
            var r = await dcom.Session.Client.PostAsync($"{Ca}/historique", corps);
            await Session.Verifier(r, HttpStatusCode.OK, "import du CA historique");
            return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        }

        var apercu = await ImporterAsync(false);
        Assert.Equal((2, 1, 1, 0), (apercu["aImporter"]!.GetValue<int>(), apercu["inconnus"]!.GetValue<int>(), apercu["erreurs"]!.GetValue<int>(), apercu["importes"]!.GetValue<int>()));
        Assert.Equal(0, await AvecAsync(sp => sp.GetRequiredService<CommercialDbContext>().CaHistoriques.CountAsync(h => h.PartenaireId == client)));

        var import = await ImporterAsync(true);
        Assert.Equal(2, import["importes"]!.GetValue<int>());
        // Import unique : rejoué, il ne double rien ; « remplacer » corrige.
        var rejoue = await ImporterAsync(true);
        Assert.Equal((0, 2), (rejoue["importes"]!.GetValue<int>(), rejoue["dejaImportes"]!.GetValue<int>()));
        var correction = await ImporterAsync(true, remplacer: true, contenu: $"Client;Année;Montant\r\n{nom};{a2};990000\r\n");
        Assert.Equal(1, correction["importes"]!.GetValue<int>());

        var annuel = await dcom.Session.GetOk($"{Ca}/annuel?entite=BBR");
        var annees = annuel["annees"]!.AsArray().Select(x => x!.GetValue<int>()).ToList();
        var ligne = Tableau(annuel, "lignes").Single(x => x!["partenaireId"]!.GetValue<Guid>() == client)!;
        Assert.Equal(1_250_000.50m, ligne["montants"]!.AsArray()[annees.IndexOf(a1)]!.GetValue<decimal>());
        Assert.Equal(990_000m, ligne["historique"]!.AsArray()[annees.IndexOf(a2)]!.GetValue<decimal>());
        Assert.Equal(-100m, ligne["evolution"]!.GetValue<decimal>()); // rien cette année

        var liste = await dcom.Session.GetOk($"{Ca}/historique?entite=BBR");
        var lignesClient = Tableau(liste, "lignes").Where(x => x!["partenaireId"]!.GetValue<Guid>() == client).ToList();
        Assert.Equal(2, lignesClient.Count);
        var export = await dcom.Session.GetAsync($"{Ca}/export.xlsx?entite=BBR");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType!.MediaType);

        // Retrait d'une ligne importée par erreur.
        Assert.Equal(HttpStatusCode.NoContent, (await dcom.Session.Client.DeleteAsync($"{Ca}/historique/{lignesClient[0]!.Id()}")).StatusCode);
        Assert.Equal(1, await AvecAsync(sp => sp.GetRequiredService<CommercialDbContext>().CaHistoriques.CountAsync(h => h.PartenaireId == client)));
    }
}
