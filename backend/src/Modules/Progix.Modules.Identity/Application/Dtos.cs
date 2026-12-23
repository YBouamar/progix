namespace Progix.Modules.Identity.Application;

public record LoginRequest(string Login, string Password);

/// <param name="Role">Fonction de référence : l'une des douze fonctions d'origine, celle qui porte les validations et les signatures.</param>
/// <param name="RoleLabel">Nom de la fonction de la personne, tel qu'il s'affiche.</param>
/// <param name="Fonction">Code de la fonction de la personne : une fonction créée, ou l'une des douze d'origine.</param>
/// <param name="Droits">Niveau d'accès par module : 0 aucun, 1 lecture, 2 écriture.</param>
/// <param name="Fonctionnalites">Fonctions dynamiques : niveau par fonctionnalité du catalogue (0 aucun, 1 consultation ou action autorisée, 2 ajout et modification, 3 avec suppression).</param>
public record UserDto(Guid Id, string FullName, string Email, string Role, string RoleLabel, bool VoitMontants, bool IsActive, string? PhoneNumber, DateTime? LastLoginAt, string Login = "",
    string Fonction = "", Dictionary<string, int>? Droits = null, DateOnly? DateArrivee = null, DateOnly? DateDepart = null,
    Dictionary<string, int>? Fonctionnalites = null, IReadOnlyList<string>? Qualites = null, bool SeulementAffectations = false, bool AccesComplet = false, string? PageArrivee = null, string? Entite = null, DateTime? SupprimeLe = null);

public record CreateUserRequest(string Prenom, string Nom, string Email, string Role, string Password, string? Entite = null);

public record UpdateUserRequest(string FullName, string Email, string Role, bool IsActive, DateOnly? DateArrivee = null, DateOnly? DateDepart = null, string? Entite = null);

public record ResetPasswordRequest(string NewPassword);

public record UpdateProfileRequest(string FullName, string? PhoneNumber);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record RoleDto(string Code, string Label, bool VoitMontants, string Reference, bool Origine);
