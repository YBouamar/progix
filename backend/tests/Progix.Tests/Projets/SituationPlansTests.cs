using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;
using static Progix.Modules.Projets.Domain.SituationPlans;

namespace Progix.Tests.Projets;

/// <summary>Plans validés par l'ingénieur d'exécution avant le bureau de contrôle (2026-12-24).</summary>
public class SituationPlansTests
{
    private static readonly DateTime T = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private static readonly VersionPlan A = new() { Id = Guid.NewGuid(), Lettre = 'A' };

    private static EmpreinteFichiers F(string cle = "f1", params string[] categories) =>
        new(cle, (categories.Length == 0 ? [VersionPlan.Plan, VersionPlan.Modele] : categories).ToHashSet(), T, "Dessinateur");
    private static ControlePlans Avis(bool bons, string cle = "f1", int heure = 1, VersionPlan? v = null) =>
        new() { VersionId = (v ?? A).Id, Lettre = (v ?? A).Lettre, Bons = bons, Motif = bons ? null : "Cotes manquantes", Par = "Salma", Fichiers = cle, CreatedAt = T.AddHours(heure) };
    private static EnvoiBct Envoi(string? reponse, int heure = 3, bool annule = false) =>
        new() { Numero = 1, Lettre = 'A', Reponse = reponse, ReponseSaisieLe = reponse is null ? null : T.AddHours(heure), AnnuleLe = annule ? T : null };
    private static Situation S(EmpreinteFichiers? f, ControlePlans[]? avis = null, EnvoiBct[]? envois = null, VersionPlan? v = null, int faites = 0, int dessinateurs = 1, decimal surface = 300) =>
        Pour(faites, v ?? A, f, dessinateurs, surface, avis ?? [], envois ?? []);

    [Fact]
    public void Les_plans_sont_prets_avec_leurs_pieces_et_un_dossier_qui_peut_se_terminer()
    {
        Assert.Equal(EnPreparation, Pour(0, null, null, 1, 300, [], []).Code);
        Assert.Contains("le modèle de calcul", S(F("f1", VersionPlan.Plan)).Manque);
        Assert.Contains("dessinateur", S(F(), dessinateurs: 0).Manque);
        Assert.Contains("surface", S(F(), surface: 0).Manque);
        Assert.Contains("arrêté", S(F(), v: new VersionPlan { Lettre = 'A', Etat = ExecutionDalle.Arrete }).Manque);
        Assert.Equal((AValider, false), (S(F()).Code, S(F()).Change));
        // Dossier terminé : ce qui a été relevé à la clôture ne se redemande pas.
        Assert.Equal(AValider, S(F(), v: new VersionPlan { Lettre = 'A', Etat = ExecutionDalle.Termine }, dessinateurs: 0).Code);
        Assert.Equal(Partis, S(F(), envois: [Envoi(null)]).Code);
        Assert.Equal(Partis, S(F(), faites: 2).Code);
    }

    [Fact]
    public void L_accord_vaut_pour_ces_fichiers_cette_version_et_jusqu_a_la_reponse()
    {
        Assert.Null(RefusEnvoi(S(F(), [Avis(true)]), 'A', true));
        // Un fichier changé, une MODIF, une réponse du bureau : nouvelle validation.
        var change = S(F("f2"), [Avis(true)]);
        Assert.Equal((AValider, true), (change.Code, change.Change));
        Assert.Contains("ont changé", RefusEnvoi(change, 'A', true));
        Assert.Equal(AValider, S(F(), [Avis(true)], v: new VersionPlan { Id = Guid.NewGuid(), Lettre = 'B' }).Code);
        Assert.Equal(RefusesBct, S(F(), [Avis(true)], [Envoi(EnvoiBct.NonValide)]).Code);
        Assert.Equal(AValider, S(F(), [Avis(true)], [Envoi(EnvoiBct.Valide)]).Code);
        Assert.Equal(Bons, S(F(), [Avis(true), Avis(true, heure: 5)], [Envoi(EnvoiBct.NonValide)]).Code);
        // Envoi déclaré par erreur puis annulé : l'accord tient toujours.
        Assert.Equal(Bons, S(F(), [Avis(true)], [Envoi(null, annule: true)]).Code);
    }

    [Fact]
    public void Des_plans_renvoyes_attendent_un_changement_ou_un_nouvel_avis()
    {
        var s = S(F(), [Avis(true), Avis(false, heure: 2)]);
        Assert.Equal(Renvoyes, s.Code);
        Assert.Contains("Cotes manquantes", RefusEnvoi(s, 'A', true));
        Assert.Contains("déjà renvoyés", RefusRenvoyer(s, "x"));
        Assert.Null(RefusValider(s));
        Assert.Equal(AValider, S(F("f2"), [Avis(false)]).Code);
        Assert.Contains("pourquoi", RefusRenvoyer(S(F()), " "));
        Assert.Null(RefusRenvoyer(S(F(), [Avis(true)]), "Cotes"));
        Assert.Contains("déjà déclarés bons", RefusValider(S(F(), [Avis(true)])));
        Assert.Contains("affectez-le", RefusEnvoi(S(F()), 'A', false));
    }

    private static List<NotificationsEtapes.Avis> Cloche(Situation s, string role, bool ingenieur = false, bool dessin = false) =>
        NotificationsEtapes.PourPlans(s, A, F(), 0, null, ingenieur ? T.AddDays(-3) : null, dessin, f => Droits.Origine(role).NiveauEffectif(f) > Droits.Aucun).ToList();

    [Fact]
    public void La_cloche_previent_l_ingenieur_puis_ceux_qui_envoient_ou_le_bureau_de_dessin()
    {
        var pret = Assert.Single(Cloche(S(F()), Roles.Ingenieur, ingenieur: true));
        Assert.Equal((NotificationsEtapes.AValider, T, "plans-A-0"), (pret.Genre, pret.Le, pret.Cle));
        Assert.Empty(Cloche(S(F()), Roles.Ingenieur));
        Assert.Empty(Cloche(S(F()), Roles.DessinateurChef, dessin: true));
        var bons = S(F(), [Avis(true)]);
        Assert.Single(Cloche(bons, Roles.DessinateurChef, dessin: true));
        Assert.Single(Cloche(bons, Roles.ResponsableAdministratif));
        // Le directeur et le chef de projet ne reçoivent que les validations qui leur reviennent (décidé le 2026-11-12).
        foreach (var role in new[] { Roles.Directeur, Roles.ChefProjet }) Assert.Empty(Cloche(bons, role));
        var renvoi = Assert.Single(Cloche(S(F(), [Avis(false)]), Roles.Dessinateur, dessin: true));
        Assert.Equal((NotificationsEtapes.PlansRenvoyes, "Salma"), (renvoi.Genre, renvoi.Par));
        Assert.Contains("Cotes manquantes", renvoi.Texte);
        Assert.Empty(Cloche(S(F(), [Avis(false)]), Roles.ResponsableAdministratif));
    }
}
