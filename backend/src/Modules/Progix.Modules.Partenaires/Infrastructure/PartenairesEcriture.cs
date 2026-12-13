using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Infrastructure;

/// <summary>
/// Création de partenaires depuis l'activité commerciale (lot 1) : mêmes contrôles que la fiche (type, catégorie, identifiants), même règle des
/// doublons (<see cref="DoublonsPartenaires"/>). Une coordonnée existante ne se remplace jamais par ce chemin : qui ne la voit pas peut
/// seulement compléter une coordonnée vide (règle d'Accroch', BUSINESS_RULES 15).
/// </summary>
public class PartenairesEcriture(PartenairesDbContext db, ILogger<PartenairesEcriture> journal) : IPartenairesEcriture
{
    public Task<DoublonsPartenaire> DoublonsAsync(string? nom, string? telephone, string? ice, string? cin, CancellationToken ct = default) =>
        DoublonsPartenaires.ChercherAsync(db, nom, telephone, ice, cin, null, ct);

    public async Task<CreationPartenaire> CreerAsync(NouveauPartenaire partenaire, bool malgreDoublonsProbables, string par, CancellationToken ct = default)
    {
        var (input, refus) = VersInput(partenaire);
        if (input is null) return new CreationPartenaire(null, DoublonsPartenaire.Aucun, refus);

        var p = new Partenaire();
        PartenairesEndpoints.Appliquer(p, input);
        p.Contacts = (input.Contacts ?? []).Select(c => new Contact { Nom = c.Nom.Trim(), Fonction = Net(c.Fonction), Telephone = Net(c.Telephone), Email = Net(c.Email) }).ToList();

        // Les identifiants contrôlés sont ceux qui seront enregistrés (un ICE n'est gardé que pour une personne morale, une CIN que pour une personne physique).
        var doublons = await DoublonsPartenaires.ChercherAsync(db, partenaire.Nom, p.Telephone, p.Ice, p.Cin, null, ct);
        if (doublons.Bloquants.Count > 0)
            return new CreationPartenaire(null, doublons, PartenairesEndpoints.MessageDoublon(doublons.Bloquants[0].Nom));
        if (doublons.Probables.Count > 0 && !malgreDoublonsProbables)
            return new CreationPartenaire(null, doublons, MessageProbables);

        db.Partenaires.Add(p);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Même ICE ou même CIN enregistré au même instant : l'index unique a parlé, on renvoie le doublon trouvé.
            db.Entry(p).State = EntityState.Detached;
            foreach (var c in p.Contacts) db.Entry(c).State = EntityState.Detached;
            var apres = await DoublonsPartenaires.ChercherAsync(db, partenaire.Nom, p.Telephone, p.Ice, p.Cin, null, ct);
            if (apres.Bloquants.Count == 0) throw;
            return new CreationPartenaire(null, apres, PartenairesEndpoints.MessageDoublon(apres.Bloquants[0].Nom));
        }
        journal.LogInformation("Partenaire {Id} ({Nom}) créé depuis l'activité commerciale par {Par}.", p.Id, p.NomAffiche, par);
        return new CreationPartenaire(p.Id, doublons, null);
    }

    public async Task<string?> CompleterCoordonneesAsync(Guid partenaireId, string? telephone, string? email, CancellationToken ct = default)
    {
        var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == partenaireId, ct);
        if (p is null) return "Client ou partenaire introuvable.";
        if (p.EntiteGroupe is not null) return "Les coordonnées d'une société du groupe suivent le Paramétrage.";
        var (tel, mail, refus) = Completer(p.Telephone, p.Email, telephone, email);
        if (refus is not null) return refus;
        if (tel is not null) p.Telephone = tel;
        if (mail is not null) p.Email = mail;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> AjouterContactAsync(Guid partenaireId, ContactPartenaire contact, CancellationToken ct = default)
    {
        if (ValiderContact(contact) is { } refus) return refus;
        var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == partenaireId, ct);
        if (p is null) return "Client ou partenaire introuvable.";
        // Les contacts d'une société du groupe se modifient aussi sur sa fiche : l'ajout est permis.
        db.Contacts.Add(new Contact { PartenaireId = partenaireId, Nom = contact.Nom.Trim(), Fonction = Net(contact.Fonction), Telephone = Net(contact.Telephone), Email = Net(contact.Email) });
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    internal const string MessageProbables =
        "Un client ou partenaire au même nom ou au même téléphone existe déjà : vérifiez qu'il ne s'agit pas du même avant de confirmer la création.";

    private static string? Net(string? s) => DoublonsPartenaires.Net(s);

    /// <summary>
    /// Saisie de la fiche tirée d'un partenaire à créer, ou motif du refus. Personne physique : le nom s'écrit « prénom nom », le premier mot
    /// devient le prénom et le reste le nom de famille ; civilité laissée vide (on ne la devine pas), nationalité marocaine comme à l'import.
    /// </summary>
    internal static (PartenaireInput? Input, string? Refus) VersInput(NouveauPartenaire n)
    {
        if (!TypesPartenaire.Labels.ContainsKey(n.Type)) return (null, $"Type de partenaire « {n.Type} » inconnu.");
        var nom = Net(n.Nom);
        if (nom is null) return (null, "Le nom est obligatoire.");
        string? prenom = null, nomFamille = null;
        if (n.Nature == Natures.Physique)
        {
            var mots = nom.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (mots.Length < 2) return (null, "Personne physique : indiquez le prénom puis le nom.");
            (prenom, nomFamille) = (mots[0], mots[1]);
            if (prenom.Length > 100 || nomFamille.Length > 100) return (null, "Le prénom et le nom comptent 100 caractères au plus.");
        }
        else if (nom.Length > 200) return (null, "Le nom compte 200 caractères au plus.");
        foreach (var c in n.Contacts ?? [])
            if (ValiderContact(c) is { } refusContact) return (null, refusContact);
        if (Trop(n.Rc, 50) || Trop(n.IdentifiantFiscal, 30) || Trop(n.Patente, 30) || Trop(n.Cin, 20) || Trop(n.Adresse, 300) || Trop(n.Ville, 100)
            || Trop(n.Telephone, 30) || Trop(n.Email, 200))
            return (null, "Une des valeurs saisies est trop longue.");

        var physique = n.Nature == Natures.Physique;
        var input = new PartenaireInput(n.Type, n.Nature,
            RaisonSociale: physique ? null : nom, Ice: DoublonsPartenaires.IceNet(n.Ice), Rc: Net(n.Rc), IdentifiantFiscal: Net(n.IdentifiantFiscal), Patente: Net(n.Patente),
            Civilite: null, NomFamille: nomFamille, Prenom: prenom, Cin: DoublonsPartenaires.CinNet(n.Cin), Nationalite: physique ? "Marocaine" : null,
            DateNaissance: null, LieuNaissance: null, Adresse: Net(n.Adresse), Ville: Net(n.Ville), Telephone: Net(n.Telephone), Email: Net(n.Email),
            ExonereTva: false, Contacts: (n.Contacts ?? []).Select(c => new ContactDto(null, c.Nom, c.Fonction, c.Telephone, c.Email)).ToList());
        var erreurs = PartenairesEndpoints.Valider(input);
        return erreurs.Count > 0 ? (null, string.Join(" ", erreurs.Values.SelectMany(x => x))) : (input, null);
    }

    private static bool Trop(string? s, int max) => (Net(s)?.Length ?? 0) > max;

    internal static string? ValiderContact(ContactPartenaire c)
    {
        var nom = Net(c.Nom);
        if (nom is null) return "Le nom du contact est obligatoire.";
        if (nom.Length > 200 || Trop(c.Fonction, 100) || Trop(c.Telephone, 30) || Trop(c.Email, 200)) return "Une des valeurs du contact est trop longue.";
        if (Net(c.Email) is { } e && !e.Contains('@')) return "Adresse e-mail du contact invalide.";
        return null;
    }

    /// <summary>
    /// Coordonnées à écrire sur la fiche, ou motif du refus (rien n'est alors écrit). Une coordonnée ne s'écrit que si elle est vide sur la fiche ;
    /// une coordonnée déjà renseignée est refusée sans être comparée, pour ne pas révéler sa valeur à qui ne la voit pas.
    /// </summary>
    internal static (string? Telephone, string? Email, string? Refus) Completer(string? telephoneActuel, string? emailActuel, string? telephone, string? email)
    {
        var tel = Net(telephone);
        var mail = Net(email);
        if (tel is null && mail is null) return (null, null, "Aucune coordonnée à compléter.");
        if (tel is not null && tel.Length > 30) return (null, null, "Le téléphone compte 30 caractères au plus.");
        if (mail is not null && (mail.Length > 200 || !mail.Contains('@'))) return (null, null, "Adresse e-mail invalide.");
        var telPris = tel is not null && Net(telephoneActuel) is not null;
        var mailPris = mail is not null && Net(emailActuel) is not null;
        var deja = (telPris, mailPris) switch
        {
            (true, true) => "Le téléphone et le courriel sont déjà renseignés",
            (true, false) => "Le téléphone est déjà renseigné",
            (false, true) => "Le courriel est déjà renseigné",
            _ => null,
        };
        return deja is null ? (tel, mail, null) : (null, null, $"{deja} sur la fiche : une coordonnée existante ne se remplace pas.");
    }
}
