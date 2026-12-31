namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Suppression d'un devis (décidé le 2026-11-30) : seulement un brouillon sans chiffrage, c'est-à-dire sans dalle
/// ou dont aucune dalle n'a de ratio actif, ratio passif, ratio de l'offre, ancrage ni gaine saisi.
/// La surface, reprise de la dalle, ne compte pas. Un brouillon chiffré ne se supprime plus.
/// </summary>
public static class SuppressionDevis
{
    public static bool SansDonnees(DevisEntete d) => d.Lignes.All(l =>
        l.RatioActif == 0 && l.RatioPassif == 0 && l.RatioPassifMoyen is null && l.Systemes.All(s => s.Ancrages == 0 && s.Gaine == 0) && l.Poutres.All(Poutres.Vide));

    public static bool Supprimable(DevisEntete d) => d.Etat == EtatsDevis.Brouillon && SansDonnees(d);
}
