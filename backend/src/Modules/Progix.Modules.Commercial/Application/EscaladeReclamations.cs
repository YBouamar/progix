using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Tâche de fond, toutes les 15 minutes : escalade aux détenteurs du droit de réaffectation (le directeur commercial) et au responsable désigné
/// des réclamations dont l'échéance de traitement est dépassée, une seule fois par échéance. L'escalade est remise à zéro quand l'échéance
/// est recalculée (renvoi en traitement, réaffectation), donc une nouvelle échéance dépassée escalade de nouveau.
/// </summary>
public class EscaladeReclamations(CommercialDbContext db, ServiceAvis avis, IUtilisateursLookup utilisateurs)
{
    /// <returns>Nombre de réclamations escaladées par cette exécution.</returns>
    /// <remarks>Sans paramètre : Hangfire l'appelle par une expression sans valeur facultative.</remarks>
    public async Task<int> ExecuterAsync()
    {
        var ct = CancellationToken.None;
        var maintenant = DateTime.UtcNow;
        var enRetard = await db.Reclamations.AsNoTracking()
            .Where(r => r.Etape == EtapesReclamation.Traitement && r.Echeance < maintenant && r.EscaladeLe == null)
            .Select(r => new { r.Id, r.Numero, r.Entite, r.ResponsableId, r.FicheId })
            .ToListAsync(ct);
        var escaladees = 0;
        foreach (var r in enRetard)
        {
            // Mise à jour conditionnelle : si deux exécutions se croisent, une seule prend la réclamation et avertit.
            var pris = await db.Reclamations.Where(x => x.Id == r.Id && x.EscaladeLe == null && x.Etape == EtapesReclamation.Traitement)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EscaladeLe, maintenant), ct);
            if (pris == 0) continue;
            escaladees++;
            var client = await db.Fiches.AsNoTracking().Where(f => f.Id == r.FicheId).Select(f => f.RaisonSociale).FirstOrDefaultAsync(ct) ?? "";
            var titre = $"Réclamation hors délai : {r.Numero} ({client})";
            var lien = $"/commercial/reclamations/{r.Id}";
            const string texte = "Le délai de traitement est dépassé.";
            // Un seul avis par personne, même si le responsable détient aussi le droit de réaffectation.
            var destinataires = (await utilisateurs.AvecDroitAsync(Droits.ComReclamationsReaffectation, Droits.Consultation, ct)).Select(u => u.Id).ToList();
            if (r.ResponsableId is { } responsable) destinataires.Add(responsable);
            await avis.AvertirAsync(destinataires, GenresAvis.Alerte, titre, texte, lien, r.Entite, null, ct);
        }
        return escaladees;
    }
}
