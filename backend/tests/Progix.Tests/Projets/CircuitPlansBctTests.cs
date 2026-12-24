using System.Security.Claims;
using Progix.Modules.Identity.Infrastructure;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;
using static Progix.Modules.Projets.Domain.CircuitPlansBct;

namespace Progix.Tests.Projets;

/// <summary>Circuit du bureau de contrôle (décidé le 2026-12-22) : situation d'une dalle, dates, réponses et avis.</summary>
public class CircuitPlansBctTests
{
    private static readonly DateOnly Jour = new(2026, 12, 22);
    private static readonly DateTime T = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid B1 = Guid.NewGuid(), B2 = Guid.NewGuid();

    private static EnvoiBct Envoi(int n, Guid? b, string? reponse = null, bool annule = false, char lettre = 'A') => new()
    {
        Numero = n, BordereauId = b, Lettre = lettre, EnvoyeLe = Jour.AddDays(-n), Reponse = reponse, Motif = reponse == EnvoiBct.NonValide ? "Enrobage" : null, DeclarePar = "Dessinateur",
        ReponsePar = reponse is null ? null : "Ingénieur", ReponseSaisieLe = reponse is null ? null : T.AddHours(1), CreatedAt = T, AnnuleLe = annule ? T : null,
    };
    private static BordereauDalle Bord(Guid id, bool signe = true, bool annule = false, char lettre = 'A') => new(id, signe, annule, lettre);

    [Fact]
    public void La_situation_suit_le_bordereau_l_envoi_puis_la_reponse()
    {
        Assert.Equal("Bordereau à générer", Etat(0, 'A', [], []).Label);
        Assert.Equal(ASigner, Etat(0, 'A', [], [Bord(B1, signe: false)]).Code);
        Assert.Equal("Bordereau prêt", Etat(1, 'A', [], [Bord(B1)]).Label);
        Assert.Equal("Envoyée au BCT le 21/12/2026", Etat(1, 'A', [Envoi(1, B1)], [Bord(B1)]).Label);
        Assert.Equal("Non validée (n° 1)", Etat(1, 'A', [Envoi(1, B1, EnvoiBct.NonValide)], [Bord(B1)]).Label);
        // Plans repris en B : la dalle reste non validée jusqu'au bordereau de la version B.
        EnvoiBct[] refuse = [Envoi(1, B1, EnvoiBct.NonValide)];
        Assert.Equal(NonValidee, Etat(1, 'B', refuse, [Bord(B1)]).Code);
        Assert.Equal(Pret, Etat(1, 'B', refuse, [Bord(B1), Bord(B2, lettre: 'B')]).Code);
        Assert.Equal("Validée par le BCT", Etat(2, 'B', [.. refuse, Envoi(2, B2, EnvoiBct.Valide, lettre: 'B')], []).Label);
    }

    [Fact]
    public void Un_bordereau_annule_deja_envoye_ou_d_une_autre_version_ne_sert_plus()
    {
        Assert.Equal(AGenerer, Etat(1, 'A', [], [Bord(B1, annule: true)]).Code);
        Assert.Equal(AGenerer, Etat(1, 'B', [], [Bord(B1)]).Code);
        // Envoi annulé (déclaré par erreur) : le même bordereau resservira.
        Assert.Equal(Pret, Etat(1, 'A', [Envoi(1, B1, annule: true)], [Bord(B1)]).Code);
        // Étape 2 déverrouillée après une validation : un nouveau bordereau est à faire.
        Assert.Equal(AGenerer, Etat(1, 'A', [Envoi(1, B1, EnvoiBct.Valide)], [Bord(B1)]).Code);
    }

    [Fact]
    public void Dates_et_motif_d_une_reponse()
    {
        Assert.Contains("futur", RefusDateEnvoi(Jour.AddDays(1), Jour, Jour));
        Assert.Contains("précéder", RefusDateEnvoi(Jour.AddDays(-1), Jour, Jour));
        Assert.Contains("obligatoire", RefusDateEnvoi(null, Jour, Jour));
        Assert.Null(RefusDateEnvoi(Jour, Jour, Jour));

        var e = Envoi(1, B1);
        Assert.Null(RefusReponse(e, true, null, Jour, Jour));
        Assert.Contains("motif", RefusReponse(e, false, " ", Jour, Jour));
        Assert.Null(RefusReponse(e, false, "Enrobage", Jour, Jour));
        Assert.Contains("futur", RefusReponse(e, true, null, Jour.AddDays(1), Jour));
        Assert.Contains("précéder", RefusReponse(e, true, null, e.EnvoyeLe.AddDays(-1), Jour));
        Assert.Contains("déjà reçu", RefusReponse(Envoi(1, B1, EnvoiBct.Valide), true, null, Jour, Jour));
        Assert.Contains("annulé", RefusReponse(Envoi(1, B1, annule: true), true, null, Jour, Jour));
    }

    [Fact]
    public void Pas_de_nouveau_bordereau_en_attente_de_reponse_ni_apres_la_validation()
    {
        Assert.Null(RefusBordereau(1, null));
        Assert.Contains("n° 3", RefusBordereau(1, Envoi(3, B1)));
        Assert.Contains("validés", RefusBordereau(2, null));
    }

    private static List<NotificationsEtapes.Avis> Avis(int faites, EnvoiBct[] envois, string role, bool concerne = false, bool rouverte = false, string plans = SituationPlans.AValider) =>
        NotificationsEtapes.PourBct(faites, envois, (T, "Autre"), rouverte, f => Personne(role).Peut(f), concerne, plans).ToList();

    private static ClaimsPrincipal Personne(string role) => new(new ClaimsIdentity(Droits.Revendications(Droits.Origine(role)).Append(new Claim(ClaimTypes.Role, role)), "test"));

    [Fact]
    public void Le_bordereau_pour_toute_dalle_revient_a_trois_fonctions_et_au_directeur()
    {
        var ont = Roles.All.Select(r => r.Code).Where(c => Personne(c).Peut(Droits.BordereauBct)).OrderBy(c => c);
        Assert.Equal(new[] { Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.DessinateurChef }.OrderBy(c => c), ont);
        // Version 14 : complétée chez les fonctions d'origine déjà réglées à la main, une seule fois.
        Assert.Contains((Droits.BordereauBct, Droits.Autorise), DroitsFonctions.Completements(Roles.DessinateurChef, 13));
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.Ingenieur, 13), x => x.Code == Droits.BordereauBct);
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.DessinateurChef, 14), x => x.Code == Droits.BordereauBct);
    }

    [Fact]
    public void Le_directeur_et_le_chef_de_projet_ne_sont_pas_prevenus_de_ce_qu_ils_supervisent()
    {
        Assert.Empty(Avis(1, [], Roles.Directeur));
        Assert.Empty(Avis(1, [Envoi(1, B1)], Roles.ChefProjet));
    }

    [Fact]
    public void La_cloche_suit_le_circuit()
    {
        // Plans terminés : ils attendent l'ingénieur d'exécution (2026-12-24) ; son avis donné, c'est lui qui prévient.
        Assert.Contains("attendent la validation de l'ingénieur", Assert.Single(Avis(1, [], Roles.Dessinateur)).Texte);
        foreach (var dit in new[] { SituationPlans.Bons, SituationPlans.Renvoyes }) Assert.Empty(Avis(1, [], Roles.Dessinateur, plans: dit));
        Assert.Empty(Avis(1, [], Roles.Ingenieur));
        Assert.Contains("rouverte", Assert.Single(Avis(1, [], Roles.DessinateurChef, rouverte: true)).Texte);
        // Envoi en attente : la réponse revient aux fonctions de l'étape 2.
        Assert.Contains("réponse", Assert.Single(Avis(1, [Envoi(1, B1)], Roles.Ingenieur)).Texte);
        Assert.Empty(Avis(1, [Envoi(1, B1)], Roles.Dessinateur));
        // Refus : les personnes de la dalle, quelle que soit leur fonction, et elles seules.
        var refus = Assert.Single(Avis(1, [Envoi(1, B1, EnvoiBct.NonValide)], Roles.IngenieurChef, concerne: true));
        Assert.Equal((NotificationsEtapes.RefusBct, T.AddHours(1)), (refus.Genre, refus.Le));
        Assert.Contains("Enrobage", refus.Texte);
        Assert.Empty(Avis(1, [Envoi(1, B1, EnvoiBct.NonValide)], Roles.Dessinateur));
        // Validée : plus rien.
        Assert.Empty(Avis(2, [Envoi(1, B1, EnvoiBct.Valide)], Roles.Ingenieur, concerne: true));
    }
}
