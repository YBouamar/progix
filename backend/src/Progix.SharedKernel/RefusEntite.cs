using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Progix.SharedKernel;

/// <summary>
/// Refus d'action d'un compte limité à une société (décidé le 2026-12-12) : une seule forme, un 403 avec un corps « message »,
/// que le front affiche comme tout refus de droit. Ne concerne pas l'ouverture d'une pièce ou d'un fichier par son identifiant :
/// une pièce de l'autre société y reste inexistante (404).
/// </summary>
public static class RefusEntite
{
    /// <summary>Libellé d'une société (code inconnu : le code lui-même).</summary>
    public static string Libelle(string code) => Entites.Labels.GetValueOrDefault(code, code);

    /// <summary>Message du refus quand l'action vise un projet de l'autre société.</summary>
    public static string MessageProjet(string entiteProjet, string entiteCompte) =>
        $"Ce projet appartient à {Libelle(entiteProjet)} : votre compte est limité à {Libelle(entiteCompte)}.";

    /// <summary>Message du refus quand l'action vise une pièce, ou une société choisie, de l'autre société.</summary>
    public static string MessagePiece(string entitePiece, string entiteCompte) =>
        $"Cette pièce relève de {Libelle(entitePiece)} : votre compte est limité à {Libelle(entiteCompte)}.";

    /// <summary>Message du refus d'une action qui concerne les deux sociétés à la fois (reprise de l'ancien stock, décidé le 2026-12-13).</summary>
    public static string MessageDeuxSocietes(string quoi, string entiteCompte) =>
        $"{quoi} concerne les deux sociétés à la fois : votre compte est limité à {Libelle(entiteCompte)}. Demandez-la à une personne qui travaille pour les deux.";

    /// <summary>Réponse 403 au format commun des refus : { message }.</summary>
    public static IResult Refuser(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);

    /// <summary>Refus d'un projet de l'autre société, ou null si la personne le voit (ou si le projet n'existe pas : au point d'accès de répondre).</summary>
    public static IResult? RefusProjet(this ClaimsPrincipal u, ProjetResume? projet) =>
        projet is not null && u.EntiteImposee() is { } compte && !u.VoitEntite(projet.Entite) ? Refuser(MessageProjet(projet.Entite, compte)) : null;

    /// <summary>Refus d'une pièce ou d'une société choisie de l'autre société, ou null si la personne la voit.</summary>
    public static IResult? RefusPiece(this ClaimsPrincipal u, string? entitePiece) =>
        entitePiece is not null && u.EntiteImposee() is { } compte && !u.VoitEntite(entitePiece) ? Refuser(MessagePiece(entitePiece, compte)) : null;
}
