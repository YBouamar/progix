using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Notifications de changement d'étape : chacun est prévenu quand c'est son tour.
/// Une fonction est concernée par l'étape en cours d'une dalle si elle la réalise, ou si l'étape attend sa validation.
/// Le directeur et le chef de projet, qui peuvent tout réaliser, ne sont prévenus que des validations qui leur reviennent.
/// </summary>
public static class NotificationsEtapes
{
    public const string ATour = "a_tour";
    public const string AValider = "a_valider";

    /// <summary>Avis d'affectation : la personne vient d'être affectée à une dalle (étude, exécution) ou à un projet.</summary>
    public const string Affecte = "affecte";

    /// <summary>Plans refusés par le bureau de contrôle (décidé le 2026-12-22) : avis aux dessinateurs affectés à la dalle et à l'ingénieur d'exécution du projet.</summary>
    public const string RefusBct = "refus_bct";

    /// <summary>Plans renvoyés par l'ingénieur d'exécution avant leur envoi (2026-12-24).</summary>
    public const string PlansRenvoyes = "plans_renvoyes";

    /// <summary>Suivi du bureau de dessin (2026-12-24) : dossier terminé ou rouvert, envoi et réponse du bureau de contrôle, dessinateur affecté.</summary>
    public const string Dessin = "dessin";

    /// <summary>Remarque ajoutée sur une dalle.</summary>
    public const string Remarque = "remarque";

    /// <summary>Fonctions qui ne suivent que les projets ou les dalles où elles sont affectées ; les autres suivent tous les projets.</summary>
    public static readonly string[] RolesAffectes = [Roles.Ingenieur, Roles.Dessinateur, Roles.ChefChantier, Roles.ChefRegion];

    /// <param name="Le">Moment où l'étape est devenue l'affaire de la personne.</param>
    /// <param name="Par">Personne dont l'action a déclenché la notification, si elle est connue.</param>
    /// <param name="Cle">Identifiant stable, pour un avis dont l'heure avance sans qu'il soit nouveau.</param>
    public record Avis(string Genre, int Numero, DateTime Le, string? Par, string Texte, string? Cle = null);

    /// <summary>Dernière action d'une étape : sa réalisation ou la plus récente de ses validations.</summary>
    public static (DateTime Le, string? Par)? DerniereAction(EtapeDalle? e)
    {
        if (e is null) return null;
        var actions = new (DateTime? Le, string? Par)[]
        {
            (e.FaitLe, e.FaitPar), (e.ValidationTechniqueLe, e.ValidationTechniquePar),
            (e.ValidationAdministrativeLe, e.ValidationAdministrativePar), (e.ValidationChantierLe, e.ValidationChantierPar),
        };
        var derniere = actions.Where(a => a.Le is not null).OrderByDescending(a => a.Le).FirstOrDefault();
        return derniere.Le is DateTime le ? (le, derniere.Par) : null;
    }

    /// <summary>Validations de l'étape qui reviennent à la personne et ne sont pas encore données.</summary>
    public static IReadOnlyList<string> ValidationsAttendues(Etapes.Definition def, EtapeDalle? e, Func<string, bool> aRole)
    {
        if (!def.DoubleValidation) return [];
        var l = new List<string>();
        var directeur = aRole(Roles.Directeur);
        if (e?.ValidationTechniqueLe is null && (directeur || aRole(Roles.ChefProjet))) l.Add("technique");
        if (e?.ValidationAdministrativeLe is null && (directeur || aRole(Roles.ResponsableAdministratif))) l.Add("administrative");
        if (def.ValidationChantier && e?.ValidationChantierLe is null && (directeur || aRole(Roles.ResponsableChantier))) l.Add("du responsable des chantiers");
        return l;
    }

    /// <summary>
    /// Avis que l'étape en cours d'une dalle vaut à la personne, ou rien.
    /// </summary>
    /// <param name="numero">Étape en cours de la dalle.</param>
    /// <param name="etape">Sa réalisation, si elle est commencée.</param>
    /// <param name="debut">Moment où elle est devenue l'étape en cours (fin de la précédente, création de la dalle, ou déverrouillage) et son auteur.</param>
    public static IEnumerable<Avis> Pour(int numero, EtapeDalle? etape, (DateTime Le, string? Par) debut, bool rouverte, Func<string, bool> aRole)
    {
        // L'étape 2 suit les envois au bureau de contrôle : voir PourBct.
        if (numero == Etapes.ValidationBct) yield break;
        // Les plans d'exécution attendent la validation des fichiers de la dalle : voir PourFichiers.
        if (numero == 1 && !rouverte) yield break;
        var def = Etapes.Get(numero);
        var realise = def.Roles.Any(aRole);
        var action = DerniereAction(etape);

        // Validations : dès que l'étape est en cours si elles précèdent la saisie, sinon dès qu'elle est réalisée.
        var attendues = ValidationsAttendues(def, etape, aRole);
        if (attendues.Count > 0)
        {
            var quoi = $"{def.Label} attend votre validation {string.Join(" et ", attendues)}.";
            if (def.ValidationAvant) yield return new(AValider, numero, debut.Le, debut.Par, quoi);
            else if (etape?.FaitLe is DateTime fait) yield return new(AValider, numero, fait, etape.FaitPar, quoi);
        }

        // Réalisation : l'étape est à faire par la fonction ; avec validations préalables, seulement une fois toutes données.
        if (!realise || etape?.FaitLe is not null) yield break;
        if (def.ValidationAvant)
        {
            if (etape?.Validee == true && action is { } a) yield return new(ATour, numero, a.Le, a.Par, $"{def.Label} est validée : à vous de la réaliser.");
        }
        else yield return new(ATour, numero, debut.Le, debut.Par, rouverte ? $"{def.Label} a été rouverte : à vous de la reprendre." : $"{def.Label} : c'est à vous.");
    }

    /// <summary>
    /// Plans d'exécution à faire (2026-12-24) : le bureau de dessin est prévenu quand les fichiers de la dalle sont validés, et de nouveau à chaque validation.
    /// Une dalle reprise à la mise en service ne prévient personne.
    /// </summary>
    /// <param name="etape1">Réalisation des plans d'exécution, si elle est faite : une validation plus ancienne n'a plus rien à annoncer.</param>
    public static IEnumerable<Avis> PourFichiers(Dalle d, EtapeDalle? etape1, Func<string, bool> aRole)
    {
        if (d.EtapesFaites >= Etapes.ValidationBct || d.FichiersRepris || d.FichiersValidesLe is not { } le || etape1?.FaitLe >= le || !Etapes.Get(1).Roles.Any(aRole)) yield break;
        yield return new(ATour, 1, le, d.FichiersValidesPar, "Fichiers validés, prêts pour les plans d'exécution.");
    }

    /// <summary>
    /// Avis du circuit du bureau de contrôle (décidé le 2026-12-22) : établir le bordereau revient aux dessinateurs, enregistrer la réponse aux fonctions
    /// de l'étape 2, et un refus prévient les personnes de la dalle.
    /// </summary>
    /// <param name="debut">Fin de l'étape 1, ou déverrouillage de l'étape 2, et son auteur.</param>
    /// <param name="concerne">Dessinateur affecté à la dalle, ou ingénieur d'exécution du projet.</param>
    /// <param name="plans">Où en sont les plans avant le bureau de contrôle (SituationPlans).</param>
    public static IEnumerable<Avis> PourBct(int etapesFaites, IReadOnlyCollection<EnvoiBct> envois, (DateTime Le, string? Par) debut, bool rouverte, Func<string, bool> aRole, bool concerne, string plans)
    {
        var dernier = envois.Where(e => e.AnnuleLe is null).MaxBy(e => e.Numero);
        if (dernier is { Reponse: EnvoiBct.NonValide, ReponseSaisieLe: { } refuse })
        {
            if (concerne) yield return new(RefusBct, Etapes.ValidationBct, refuse, dernier.ReponsePar, $"Plans non validés par le bureau de contrôle (envoi n° {dernier.Numero}) : {dernier.Motif}");
        }
        else if (etapesFaites >= Etapes.ValidationBct) yield break;
        else if (dernier is { EnAttente: true })
        {
            if (Etapes.Get(Etapes.ValidationBct).Roles.Any(aRole))
                yield return new(ATour, Etapes.ValidationBct, dernier.CreatedAt, dernier.DeclarePar, $"Plans envoyés au bureau de contrôle (envoi n° {dernier.Numero}) : enregistrez sa réponse dès sa réception.");
        }
        // Plans bons pour envoi, ou renvoyés : l'avis de l'ingénieur dit la suite (voir PourPlans).
        else if (etapesFaites == Etapes.ValidationBct - 1 && Etapes.Get(1).Roles.Any(aRole) && plans is not (SituationPlans.Bons or SituationPlans.Renvoyes)
            && !(plans == SituationPlans.AApprouver && aRole(Roles.DessinateurChef)))
            yield return new(ATour, Etapes.ValidationBct, debut.Le, debut.Par, rouverte ? "Validation BCT a été rouverte : préparez un nouvel envoi au bureau de contrôle."
                : plans == SituationPlans.AValider ? "Plans d'exécution terminés : ils attendent la validation de l'ingénieur d'exécution avant le bureau de contrôle."
                : "Plans d'exécution terminés : ils attendent l'approbation du dessinateur en chef, puis la validation de l'ingénieur d'exécution.");
    }

    /// <summary>
    /// Validation des plans avant le bureau de contrôle (2026-12-24). Plans prêts : le dessinateur en chef (2026-12-31). Approuvés : l'ingénieur d'exécution. Bons pour envoi : ceux qui envoient, sauf le directeur
    /// et le chef de projet, qui ne reçoivent que les validations qui leur reviennent (décidé le 2026-11-12). Renvoyés : le bureau de dessin.
    /// </summary>
    /// <param name="ingenieurDepuis">Affectation de la personne comme ingénieur d'exécution du projet, ou null.</param>
    /// <param name="dessin">Dessinateur affecté à la dalle, ou dessinateur en chef.</param>
    public static IEnumerable<Avis> PourPlans(SituationPlans.Situation s, VersionPlan? v, EmpreinteFichiers? fichiers, int avisDonnes, DateTime? derniereReponse, DateTime? ingenieurDepuis, bool dessin, Func<string, bool> aRole)
    {
        if (s.Code == SituationPlans.AApprouver && aRole(Roles.DessinateurChef) && v is not null && fichiers is not null)
        {
            var (le, par) = v.TermineLe is { } fin ? (fin, v.TerminePar) : (fichiers.DernierLe, fichiers.DernierPar);
            if (derniereReponse > le) (le, par) = (derniereReponse.Value, null);
            yield return new(AValider, 1, le, par, $"Plans {v.Lettre} prêts : approuvez-les avant l'ingénieur d'exécution, ou renvoyez-les.", $"approbation-{v.Lettre}-{avisDonnes}");
        }
        else if (s is { Code: SituationPlans.AValider, Approbation: { } a } && ingenieurDepuis is { } depuis)
        {
            var (le, par) = depuis > a.CreatedAt ? (depuis, null) : (a.CreatedAt, (string?)a.Par);
            yield return new(AValider, 1, le, par, $"Plans {a.Lettre} approuvés : déclarez-les bons pour envoi au bureau de contrôle, ou renvoyez-les.", $"plans-{a.Lettre}-{avisDonnes}");
        }
        else if (s is { Code: SituationPlans.Bons, Dernier: { } bons } && (dessin || aRole(Roles.ResponsableAdministratif)))
            yield return new(ATour, Etapes.ValidationBct, bons.CreatedAt, bons.Par, $"Plans {bons.Lettre} bons pour envoi : envoyez-les au bureau de contrôle avec leur bordereau.");
        else if (s is { Code: SituationPlans.Renvoyes, Dernier: { } renvoi } && dessin)
            yield return new(PlansRenvoyes, 1, renvoi.CreatedAt, renvoi.Par, $"Plans {renvoi.Lettre} {(renvoi.Niveau == ControlePlans.Dessin ? "non approuvés, à reprendre" : "renvoyés par l'ingénieur d'exécution")} : {renvoi.Motif}");
    }

    /// <summary>
    /// Suivi des plans pour le dessinateur en chef, en plus des dessinateurs de la dalle (2026-12-24) : dossier terminé ou à reprendre, envoi, réponse favorable
    /// ou étape 2 forcée. Le reste vient de Pour, PourFichiers, PourBct et PourPlans.
    /// </summary>
    public static IEnumerable<Avis> PourDessin(VersionPlan? v, EtapeDalle? etape1, EtapeDalle? etape2, IReadOnlyCollection<EnvoiBct> envois)
    {
        // Un dossier terminé avec l'étape 1 est déjà annoncé par elle : la clôture et l'étape se font d'un même geste.
        if (v is { Etat: ExecutionDalle.Termine, TermineLe: { } fin } && !envois.Any(e => e.AnnuleLe is null && e.Lettre == v.Lettre) && (etape1?.FaitLe is not { } fait || fin > fait.AddMinutes(1)))
            yield return new(Dessin, 1, fin, v.TerminePar, $"Dossier de plans {v.Lettre} terminé.");
        if (v is { Etat: ExecutionDalle.EnCours, RouvertLe: { } rouvert })
            yield return new(Dessin, 1, rouvert, v.RouvertPar, $"Dossier de plans {v.Lettre} rouvert : à reprendre.");
        if (envois.FirstOrDefault(e => e.EnAttente) is { } parti)
            yield return new(Dessin, Etapes.ValidationBct, parti.CreatedAt, parti.DeclarePar, $"Plans {parti.Lettre} envoyés au bureau de contrôle (envoi n° {parti.Numero}).");
        if (etape2?.FaitLe is not { } deux) yield break;
        var valide = envois.Where(e => e is { AnnuleLe: null, Reponse: EnvoiBct.Valide }).MaxBy(e => e.Numero);
        yield return new(Dessin, Etapes.ValidationBct, deux, etape2.FaitPar, etape2.Forcee ? "Validation du bureau de contrôle forcée : les plans sont figés."
            : valide is null ? "Plans validés par le bureau de contrôle." : $"Plans {valide.Lettre} validés par le bureau de contrôle (envoi n° {valide.Numero}).");
    }

    /// <summary>L'étape 2 est-elle l'affaire de la fonction ? Réponse attendue : les fonctions de l'étape ; envoi à faire : les dessinateurs.</summary>
    public static bool BctAFaire(bool enAttente, Func<string, bool> aRole) => Etapes.Get(enAttente ? Etapes.ValidationBct : 1).Roles.Any(aRole);
}
