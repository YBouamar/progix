using System.Text.Json;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Un projet n'a qu'un seul devis validé. À la validation d'un devis, les autres devis du projet encore ouverts (brouillon ou envoyé) sont annulés.
/// Les devis expirés, remplacés ou déjà rejetés gardent leur état : ils n'étaient plus en jeu.
/// Projet lancé (chantier commencé, ou terminé ; un contrat seul ne suffit pas) : une variante peut être validée par le client alors qu'un devis l'est déjà ;
/// le devis validé jusque-là est alors remplacé (il n'est pas annulé : le chantier s'est fait sur lui).
/// </summary>
public static class ValidationDevis
{
    /// <summary>Motif de refus : un autre devis du projet est déjà validé. Null si la validation est possible (toujours, sur un projet lancé).</summary>
    public static string? Refus(DevisEntete a_valider, IEnumerable<DevisEntete> autres, bool projetLance = false) =>
        !projetLance && autres.FirstOrDefault(x => x.Id != a_valider.Id && x.ProjetId == a_valider.ProjetId && x.Etat == EtatsDevis.Valide) is { } deja
            ? $"Le devis {deja.Numero} (version {deja.Version}) est déjà validé pour ce projet : un seul devis se valide. Rejetez-le ou créez-en une nouvelle version."
            : null;

    /// <summary>Devis du projet à annuler quand celui-ci est validé : les autres brouillons et devis envoyés.</summary>
    public static List<DevisEntete> AAnnuler(DevisEntete valide, IEnumerable<DevisEntete> autres) =>
        autres.Where(x => x.Id != valide.Id && x.ProjetId == valide.ProjetId && x.Etat is EtatsDevis.Brouillon or EtatsDevis.Envoye).ToList();

    /// <summary>Projet lancé : devis déjà validés que la variante validée remplace.</summary>
    public static List<DevisEntete> ARemplacer(DevisEntete valide, IEnumerable<DevisEntete> autres, bool projetLance) =>
        !projetLance ? [] : autres.Where(x => x.Id != valide.Id && x.ProjetId == valide.ProjetId && x.Etat == EtatsDevis.Valide).ToList();

    public static string MotifAnnulation(DevisEntete valide) => $"Annulé automatiquement : le devis {valide.Numero} (version {valide.Version}) a été validé pour ce projet.";

    /// <summary>Motif de refus de l'envoi : le brouillon doit d'abord être validé en interne. Null si l'envoi est possible.</summary>
    public static string? RefusEnvoi(DevisEntete d) => d.RevueEtat switch
    {
        RevuesDevis.Validee => null,
        RevuesDevis.Refusee => "Ce brouillon a été refusé à la relecture : corrigez-le d'après la remarque, il doit ensuite être validé par le chef de projet ou le directeur avant l'envoi.",
        _ => "Le brouillon doit d'abord être validé par le chef de projet ou le directeur avant d'être marqué envoyé.",
    };

    /// <summary>Relecture du brouillon : validation, ou refus avec une remarque obligatoire. Renvoie un motif de refus, sinon null.</summary>
    public static string? Reviser(DevisEntete d, bool valide, string? remarque, string par, DateTime le)
    {
        if (d.Etat != EtatsDevis.Brouillon) return "Seul un brouillon se relit : les devis déjà envoyés suivent leur propre circuit.";
        if (!valide && string.IsNullOrWhiteSpace(remarque)) return "La remarque est obligatoire pour refuser un brouillon : dites pourquoi il n'est pas validé.";
        d.RevueEtat = valide ? RevuesDevis.Validee : RevuesDevis.Refusee;
        d.RevuePar = par; d.RevueLe = le;
        d.RevueRemarque = string.IsNullOrWhiteSpace(remarque) ? null : remarque.Trim();
        return null;
    }

    /// <summary>Le contenu du brouillon a changé : la relecture ne vaut plus. Renvoie vrai s'il y en avait une.</summary>
    public static bool ReinitialiserRevue(DevisEntete d)
    {
        var avait = d.RevueEtat is not null;
        d.RevueEtat = null; d.RevuePar = null; d.RevueLe = null; d.RevueRemarque = null;
        return avait;
    }

    /// <summary>
    /// Tout ce que porte le brouillon sauf son ingénieur, pour savoir si un enregistrement change autre chose que lui.
    /// Décimaux ramenés à la précision de la base : 12,5 et 12,50 sont la même valeur.
    /// </summary>
    public static string Contenu(DevisEntete d)
    {
        static decimal N(decimal v) => Math.Round(v, 4) / 1.0000000000000000000000000000m;
        return JsonSerializer.Serialize(new
        {
            d.DateDevis, d.DureeValidite, d.Variante, d.CommercialId, d.CommercialNom, Ratio = N(d.RatioPassifSaisi ?? -1), Remise = N(d.RemiseM2), d.RemiseType, RemiseV = N(d.RemiseValeur), d.RemiseMotif, d.PrixLibre, d.ModalitesContrat,
            Echeances = d.Echeances.Select(e => new { e.Label, P = N(e.Pourcentage), e.Retenue }),
            Forfait = N(d.Forfait), d.ExonereTva, HT = N(d.NetHT), TTC = N(d.TotalTTC),
            Lignes = d.Lignes.OrderBy(l => l.Ordre).ThenBy(l => l.Id).Select(l => new
            {
                l.Id, l.Reference, l.Emplacement, S = N(l.Surface), A = N(l.RatioActif), P = N(l.RatioPassif), M = N(l.RatioPassifMoyen ?? -1), l.EtageCommun, Prix = N(l.PrixM2), l.Unite, Q = N(l.Quantite), HT = N(l.MontantHT), R = N(l.RemiseM2),
                Systemes = l.Systemes.Select(s => new { s.Torons, s.Ancrages, G = N(s.Gaine) }),
            }),
        });
    }

    /// <summary>
    /// État retrouvé d'une version remplacée quand la version qui l'avait remplacée (un brouillon) est supprimée :
    /// validée si elle l'avait été, sinon envoyée (l'expiration se recalcule ensuite). Null si l'état ne se déduit pas.
    /// </summary>
    public static string? EtatAvantRemplacement(DevisEntete d) =>
        d.Etat != EtatsDevis.Remplace ? null : d.ValideLe is not null ? EtatsDevis.Valide : d.EnvoyeLe is not null ? EtatsDevis.Envoye : null;
}

/// <summary>Résultats de la relecture interne d'un brouillon.</summary>
public static class RevuesDevis
{
    public const string Validee = "validee";
    public const string Refusee = "refusee";
}

/// <summary>
/// Devis d'un projet vus par l'activité commerciale (lot 4) : événements poussés aux affaires (<see cref="ISuiviAffaires"/>), état lu et commandé.
/// La lecture des pièces reste la source de vérité ; l'événement n'est qu'un accélérateur (réserve L10).
/// </summary>
public static class SuiviCommercialDevis
{
    /// <summary>Événement d'un devis de projet : la cible est le projet, seul lien possible entre une affaire et un devis de projet.</summary>
    public static EvenementPiece Evenement(DevisEntete d, string evenement, bool rejetDOffice = false) =>
        new(SourcesPieces.Projets, TypesPiece.Devis, d.ProjetId, d.Id, evenement, rejetDOffice);

    /// <summary>
    /// Validation d'un devis : les devis remplacés (variante validée sur un projet lancé) et ceux rejetés d'office d'abord, la validation en
    /// dernier, pour qu'un recul éventuel ne passe jamais après l'avancée. Un rejet d'office est marqué : il ne déclenche ni recul ni avis (décision D4).
    /// </summary>
    public static List<EvenementPiece> Validation(DevisEntete valide, IEnumerable<DevisEntete> remplaces, IEnumerable<DevisEntete> rejetesDOffice) =>
    [
        .. remplaces.Select(r => Evenement(r, EvenementsPiece.Remplace)),
        .. rejetesDOffice.Select(a => Evenement(a, EvenementsPiece.Rejete, rejetDOffice: true)),
        Evenement(valide, EvenementsPiece.Valide),
    ];

    /// <summary>
    /// Suppression d'un brouillon : « supprime » pour le brouillon, puis « restaure » pour la version précédente quand elle reprend son état
    /// (elle peut refaire d'une affaire une affaire accrochée). Le recul passe avant l'avancée, comme pour la validation.
    /// </summary>
    public static List<EvenementPiece> Suppression(DevisEntete brouillon, DevisEntete? restauree) =>
        restauree is null ? [Evenement(brouillon, EvenementsPiece.Supprime)] : [Evenement(brouillon, EvenementsPiece.Supprime), Evenement(restauree, EvenementsPiece.Restaure)];

    /// <summary>
    /// État lu par l'activité commerciale : un devis envoyé dont l'échéance est passée est expiré, même si l'expiration n'a pas encore été écrite
    /// en base (elle l'est à la prochaine action sur les devis). La lecture n'écrit rien.
    /// </summary>
    public static string EtatLu(DevisEntete d, DateOnly aujourdhui) =>
        d.Etat == EtatsDevis.Envoye && d.Echeance < aujourdhui ? EtatsDevis.Expire : d.Etat;

    /// <summary>
    /// Dalle ou zone commandée par un devis validé : celle qui figure sur le document remis au client. Post-tension : une ligne sans surface
    /// ou sans prix n'y figure pas ; prix libre (autres activités) : toutes les zones y figurent, même à 0 DH (décidé le 2026-12-12).
    /// </summary>
    public static bool LigneCommandee(DevisEntete d, LigneDevis l) => d.PrixLibre || (l.Surface > 0 && l.PrixM2 > 0);

    /// <summary>
    /// Commandé d'un projet : devis validés (un remplacé ou rejeté n'est plus « valide »), net HT et TTC additionnés, première validation,
    /// dalles ou zones commandées (critère « concrétisée », décision D16).
    /// </summary>
    public static CommandeProjet Commande(Guid projetId, IEnumerable<DevisEntete> devis)
    {
        var valides = devis.Where(d => d.ProjetId == projetId && d.Etat == EtatsDevis.Valide).ToList();
        return new CommandeProjet(projetId, valides.Sum(d => d.NetHT), valides.Sum(d => d.TotalTTC), valides.Min(d => d.ValideLe),
            valides.SelectMany(d => d.Lignes.Where(l => LigneCommandee(d, l)).Select(l => l.DalleId)).Distinct().ToList());
    }
}
