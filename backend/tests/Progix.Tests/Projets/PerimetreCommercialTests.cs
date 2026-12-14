using System.Security.Claims;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>
/// Commerciaux limités à leur portefeuille (décidé le 2026-12-14) : « pour les commerciaux le plus important c'est qu'ils ne peuvent voir
/// que les projets qui les concernent et uniquement en mode consultation ».
/// </summary>
public class PerimetreCommercialTests
{
    /// <summary>Technico-commercial dont la fonction a été réglée à la main avec les projets en modification et une étape de chantier.</summary>
    private static Droits.Profil TechnicoCommercialRegle() =>
        Droits.Origine(Roles.TechnicoCommercial) is var o
            ? o with { Niveaux = new Dictionary<string, int>(o.Niveaux) { [Droits.Projets] = Droits.Modification, [Droits.Dalles] = Droits.Suppression,
                [Droits.Chantier] = Droits.Modification, [Droits.Etape(3)] = Droits.Autorise, [Droits.EquipeProjet] = Droits.Modification } }
            : throw new InvalidOperationException();

    private static ClaimsPrincipal Personne(Droits.Profil p) => new(new ClaimsIdentity(Droits.Revendications(p), "test"));

    [Fact]
    public void Le_technico_commercial_est_un_commercial_limite_pas_la_direction_commerciale()
    {
        Assert.True(Droits.Origine(Roles.TechnicoCommercial).CommercialLimite);
        Assert.True(Personne(Droits.Origine(Roles.TechnicoCommercial)).CommercialLimite());
        Assert.False(Droits.Origine(Roles.DirecteurCommercial).CommercialLimite);
        Assert.False(Droits.Origine(Roles.ManagerCommercial).CommercialLimite);
        // Un ingénieur limité à ses affectations n'a pas la qualité commercial.
        Assert.False(Droits.Origine(Roles.Ingenieur).CommercialLimite);
    }

    [Fact]
    public void Les_projets_le_chantier_et_la_technique_sont_ramenes_a_la_consultation_et_leurs_actions_retirees()
    {
        var p = TechnicoCommercialRegle();
        Assert.Equal(Droits.Consultation, p.NiveauEffectif(Droits.Projets));
        Assert.Equal(Droits.Consultation, p.NiveauEffectif(Droits.Dalles));
        Assert.Equal(Droits.Consultation, p.NiveauEffectif(Droits.Chantier));
        Assert.Equal(Droits.Consultation, p.NiveauEffectif(Droits.EquipeProjet));
        Assert.Equal(Droits.Aucun, p.NiveauEffectif(Droits.Etape(3)));
        // Le réglage reste tel quel dans « Fonctions et droits » ; l'activité commerciale garde ses niveaux.
        Assert.Equal(Droits.Modification, p.Niveau(Droits.Projets));
        Assert.Equal(Droits.Modification, p.NiveauEffectif(Droits.ComAffaires));

        var u = Personne(p);
        Assert.True(u.Peut(Droits.Projets));
        Assert.False(u.Peut(Droits.Projets, Droits.Modification));
        Assert.False(u.Peut(Droits.Etape(3)));
        Assert.True(u.Peut(Droits.ComTiers, Droits.Modification));
    }

    [Fact]
    public void Une_fonction_commerciale_non_limitee_garde_ses_droits_sur_les_projets()
    {
        var o = Droits.Origine(Roles.DirecteurCommercial);
        var p = o with { Niveaux = new Dictionary<string, int>(o.Niveaux) { [Droits.Projets] = Droits.Modification } };
        Assert.Equal(Droits.Modification, p.NiveauEffectif(Droits.Projets));
        Assert.True(Personne(p).Peut(Droits.Projets, Droits.Modification));
    }

    [Fact]
    public void Un_projet_concerne_le_commercial_si_son_client_est_dans_son_portefeuille_chez_la_societe_du_projet()
    {
        var client = Guid.NewGuid();
        var portefeuille = new[] { new ClientDuPortefeuille(client, Entites.Bbr) };
        Assert.True(PerimetreCommercial.Concerne(client, Entites.Bbr, portefeuille));
        // Titulaire chez l'autre société seulement : le projet ne le concerne pas.
        Assert.False(PerimetreCommercial.Concerne(client, Entites.Apt, portefeuille));
        Assert.False(PerimetreCommercial.Concerne(Guid.NewGuid(), Entites.Bbr, portefeuille));
    }

    [Theory]
    [InlineData("/api/projets", true)]
    [InlineData("/api/projets/3f2504e0-4f89-11d3-9a0c-0305e82c3301/dalles/3f2504e0-4f89-11d3-9a0c-0305e82c3301/etapes/3/valider", true)]
    [InlineData("/api/chantier/zones/3f2504e0-4f89-11d3-9a0c-0305e82c3301/poser", true)]
    [InlineData("/api/interventions", true)]
    [InlineData("/api/commercial/affaires", false)]
    [InlineData("/api/fichiers/envois", false)]
    public void Les_familles_fermees_en_ecriture_au_commercial_limite(string chemin, bool attendu) =>
        Assert.Equal(attendu, ControleDroits.EstFamilleProjet(chemin));
}
