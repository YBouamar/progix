using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Le dessinateur en chef crée le compte d'un dessinateur, avec son mot de passe, et rien d'autre sur les comptes (2026-12-31).</summary>
public class CompteDessinateurTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Session> CompteAsync(string role) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));

    private static object Personne(string fonction, string? motDePasse, string? nom = null)
    {
        nom ??= Preparation.Lettres();
        return new { fonction, prenom = "Nadia", nom, email = $"{nom}@essai.ma", motDePasse };
    }

    private async Task<string> FonctionSurAsync(string reference)
    {
        var label = $"Adjoint {Preparation.Lettres()}";
        var vue = await Dir.PostOk("/api/habilitations", new { label, reference });
        return vue["fonctions"]!.AsArray().Single(f => f!.Texte("label") == label)!.Texte("code");
    }

    [FactIntegration]
    public async Task Le_dessinateur_en_chef_cree_un_dessinateur_qui_se_connecte_et_s_affecte()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        foreach (var fonction in new[] { Roles.DessinateurChef, await FonctionSurAsync(Roles.DessinateurChef) })
        {
            var chef = await CompteAsync(fonction);
            var cree = await chef.PostOk("/api/personnel", Personne(Roles.Dessinateur, "Secret2026"));
            Assert.DoesNotContain("Secret2026", cree.ToJsonString());
            var nouveau = await Bd.ConnecterAsync(cree.Texte("login"), "Secret2026");
            var moi = await nouveau.GetOk("/api/auth/me");
            Assert.Equal(Roles.Dessinateur, moi.Texte("role"));
            await chef.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = moi.Id() });
        }
    }

    [FactIntegration]
    public async Task Il_ne_cree_aucune_autre_fonction_et_ne_touche_pas_aux_comptes()
    {
        var chef = await CompteAsync(Roles.DessinateurChef);
        var cible = (await chef.PostOk("/api/personnel", Personne(Roles.Dessinateur, "Secret2026"))).Id();
        foreach (var fonction in new[] { Roles.Ingenieur, Roles.DessinateurChef, Roles.Directeur, await FonctionSurAsync(Roles.Dessinateur) })
        {
            await Session.Verifier(await chef.PostAsync("/api/personnel", Personne(fonction, "Secret2026")), HttpStatusCode.Forbidden, fonction);
        }
        // Mot de passe obligatoire et aux règles de la gestion des utilisateurs.
        foreach (var motDePasse in new[] { null, "", "court1", "sanschiffre" })
            Assert.Equal(HttpStatusCode.BadRequest, (await chef.PostAsync("/api/personnel", Personne(Roles.Dessinateur, motDePasse))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await chef.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await chef.PostAsync($"/api/users/{cible}/reset-password", new { newPassword = "Autre2026" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await chef.PutAsync($"/api/users/{cible}", new { fullName = "X", email = "x@essai.ma", role = Roles.Dessinateur, isActive = false })).StatusCode);
    }

    [FactIntegration]
    public async Task Pour_les_autres_fonctions_rien_ne_change()
    {
        var admin = await CompteAsync(Roles.Administrateur);
        await admin.PostOk("/api/personnel", Personne(Roles.Dessinateur, null));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync("/api/personnel", Personne(Roles.Dessinateur, "Secret2026"))).StatusCode);
        await Dir.PostOk("/api/personnel", Personne(Roles.Ingenieur, null));
        await Dir.PostOk("/api/personnel", Personne(Roles.Dessinateur, "Secret2026"));
        foreach (var role in new[] { Roles.Dessinateur, Roles.IngenieurChef, Roles.ResponsableAdministratif })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await CompteAsync(role)).PostAsync("/api/personnel", Personne(Roles.Dessinateur, "Secret2026"))).StatusCode);
    }
}
