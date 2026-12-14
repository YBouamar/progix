using Progix.Modules.Projets.Domain;
using C = Progix.Modules.Projets.Domain.ChargeCollaborateurs;

namespace Progix.Tests.Projets;

/// <summary>Charge des collaborateurs (décidé le 2026-12-14) : dossiers en cours et délai moyen de l'affectation à la remise, sur 6 mois.</summary>
public class ChargeCollaborateursTests
{
    private static readonly DateOnly Aujourdhui = new(2026, 12, 14);
    private static readonly Guid Amine = Guid.NewGuid(), Sara = Guid.NewGuid();
    private static readonly (Guid, string)[] Candidats = [(Amine, "Amine"), (Sara, "Sara")];

    private static C.Periode P(Guid user, Guid cible, DateOnly debut, DateOnly? fin = null) => new(user, cible, debut, fin);
    private static C.Livrable L(Guid cible, params DateOnly[] remises) => new(cible, remises, remises.Length > 0);
    private static C.Charge De(IReadOnlyList<C.Charge> r, Guid user) => r.Single(c => c.UserId == user);

    [Fact]
    public void Le_delai_va_de_l_affectation_a_la_remise_et_se_moyenne()
    {
        Guid d1 = Guid.NewGuid(), d2 = Guid.NewGuid();
        var r = C.Calculer(Candidats,
            [P(Amine, d1, new(2026, 10, 1)), P(Amine, d2, new(2026, 11, 1))],
            [L(d1, new DateOnly(2026, 10, 11)), L(d2, new DateOnly(2026, 11, 16))], Aujourdhui);
        var a = De(r, Amine);
        Assert.Equal(2, a.Remises);
        Assert.Equal(12.5, a.DelaiMoyen); // (10 + 15) / 2
        Assert.Equal(0, a.EnCours);
    }

    [Fact]
    public void Sans_remise_sur_six_mois_il_n_y_a_pas_de_delai()
    {
        Guid ancienne = Guid.NewGuid(), ouverte = Guid.NewGuid();
        var r = C.Calculer(Candidats,
            [P(Amine, ancienne, new(2026, 1, 1)), P(Amine, ouverte, new(2026, 12, 1))],
            [L(ancienne, new DateOnly(2026, 5, 1)), L(ouverte)], Aujourdhui);
        var a = De(r, Amine);
        Assert.Equal(0, a.Remises);
        Assert.Null(a.DelaiMoyen);
        Assert.Equal(1, a.EnCours);
        var s = De(r, Sara);
        Assert.Equal((0, 0, (double?)null), (s.EnCours, s.Remises, s.DelaiMoyen));
    }

    [Fact]
    public void En_cours_veut_dire_affecte_et_pas_encore_remis()
    {
        Guid ouverte = Guid.NewGuid(), retiree = Guid.NewGuid(), dejaRemise = Guid.NewGuid();
        var r = C.Calculer(Candidats,
            [
                P(Amine, ouverte, new(2026, 12, 1)),
                P(Amine, retiree, new(2026, 11, 1), new(2026, 11, 20)), // affectation close : plus en cours
                P(Amine, dejaRemise, new(2026, 12, 10)),               // affecté après la remise : ni en cours ni remise à lui
            ],
            [L(ouverte), L(retiree), L(dejaRemise, new DateOnly(2026, 12, 5))], Aujourdhui);
        var a = De(r, Amine);
        Assert.Equal(1, a.EnCours);
        Assert.Equal(0, a.Remises);
    }

    [Fact]
    public void La_remise_revient_a_l_affectation_active_a_sa_date()
    {
        // Sara remplace Amine : la remise du 2026-12-01 revient à Sara, affectée depuis le 2026-11-21.
        var projet = Guid.NewGuid();
        var r = C.Calculer(Candidats,
            [P(Amine, projet, new(2026, 11, 1), new(2026, 11, 20)), P(Sara, projet, new(2026, 11, 21))],
            [L(projet, new DateOnly(2026, 12, 1))], Aujourdhui);
        Assert.Equal(0, De(r, Amine).Remises);
        Assert.Equal((1, 10.0), (De(r, Sara).Remises, De(r, Sara).DelaiMoyen!.Value));
    }

    [Fact]
    public void Plusieurs_remises_la_premiere_apres_l_affectation_compte()
    {
        // Devis remis plusieurs fois (nouvelles versions) : la première remise suivant l'affectation fait le délai.
        var projet = Guid.NewGuid();
        var r = C.Calculer(Candidats, [P(Amine, projet, new(2026, 11, 10))],
            [L(projet, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 13))], Aujourdhui);
        Assert.Equal((1, 3.0), (De(r, Amine).Remises, De(r, Amine).DelaiMoyen!.Value));
    }

    [Fact]
    public void Un_projet_compte_chacune_de_ses_dalles()
    {
        // Chef de chantier affecté au projet : chaque dalle est un dossier, remis à l'étape 11.
        var projet = Guid.NewGuid();
        var r = C.Calculer(Candidats, [P(Amine, projet, new(2026, 9, 1))],
            [L(projet, new DateOnly(2026, 11, 30)), L(projet), L(projet)], Aujourdhui);
        var a = De(r, Amine);
        Assert.Equal((2, 1), (a.EnCours, a.Remises));
        Assert.Equal(90, a.DelaiMoyen);
    }

    [Fact]
    public void Le_tri_va_du_moins_charge_au_plus_charge()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        var tri = C.Trier([new(a, "A", 2, 1, 5), new(b, "B", 0, 0, null), new(c, "C", 0, 3, 12), new(d, "D", 0, 2, 4)]);
        Assert.Equal([d, c, b, a], tri.Select(x => x.UserId));
    }

    [Fact]
    public void Une_zone_de_service_est_terminee_quand_toutes_ses_etapes_actives_sont_faites()
    {
        Guid e1 = Guid.NewGuid(), e2 = Guid.NewGuid();
        var faites = new Dictionary<Guid, DateTime> { [e1] = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc) };
        Assert.Null(C.RemiseZone([e1, e2], faites));
        faites[e2] = new(2026, 12, 5, 16, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 12, 5), C.RemiseZone([e1, e2], faites));
        Assert.Null(C.RemiseZone([], faites));
    }

    [Fact]
    public void Chaque_type_nomme_son_evenement_de_remise()
    {
        Assert.Equal(["ingenieur_devis", "ingenieur", "etude", "dessinateur", "technicien", "chef_chantier"], C.Remises.Keys);
        Assert.Equal(Fonctions.IngenieurDevis, C.IngenieurDevis);
        Assert.Equal(Fonctions.ChefChantier, C.ChefChantier);
    }
}
