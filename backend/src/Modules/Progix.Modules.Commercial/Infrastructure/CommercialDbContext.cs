using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Commercial.Domain;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Activité commerciale : schéma « commercial », relié aux autres modules par identifiants seulement. Fichier gelé après le lot 0 :
/// une colonne ou une table de plus passe par une migration créée par le coordinateur entre deux paliers.
/// </summary>
public class CommercialDbContext(DbContextOptions<CommercialDbContext> options) : DbContext(options)
{
    public const string Schema = "commercial";

    public DbSet<FicheCommerciale> Fiches => Set<FicheCommerciale>();
    public DbSet<ConditionsSociete> Conditions => Set<ConditionsSociete>();
    public DbSet<HistoriquePortefeuille> Portefeuille => Set<HistoriquePortefeuille>();
    public DbSet<RegionCommerciale> Regions => Set<RegionCommerciale>();
    public DbSet<MembreEquipe> Equipe => Set<MembreEquipe>();
    public DbSet<ValeurListe> Listes => Set<ValeurListe>();
    public DbSet<ServiceReclamation> Services => Set<ServiceReclamation>();
    public DbSet<Concurrent> Concurrents => Set<Concurrent>();
    public DbSet<Affaire> Affaires => Set<Affaire>();
    public DbSet<LienAffaire> Liens => Set<LienAffaire>();
    public DbSet<ActiviteCommerciale> Activites => Set<ActiviteCommerciale>();
    public DbSet<LivraisonPrevue> LivraisonsPrevues => Set<LivraisonPrevue>();
    public DbSet<Reclamation> Reclamations => Set<Reclamation>();
    public DbSet<DemandePlafond> DemandesPlafond => Set<DemandePlafond>();
    public DbSet<OuvertureCompte> Ouvertures => Set<OuvertureCompte>();
    public DbSet<Objectif> Objectifs => Set<Objectif>();
    public DbSet<CaPrevu> CaPrevus => Set<CaPrevu>();
    public DbSet<CaHistorique> CaHistoriques => Set<CaHistorique>();
    public DbSet<PhotoBalance> PhotosBalance => Set<PhotoBalance>();
    public DbSet<SuiviImpaye> SuivisImpayes => Set<SuiviImpaye>();
    public DbSet<AvisCommercial> Avis => Set<AvisCommercial>();
    public DbSet<ParametreCommercial> Parametres => Set<ParametreCommercial>();
    public DbSet<CompteurCommercial> Compteurs => Set<CompteurCommercial>();
    public DbSet<DemandeDevis> DemandesDevis => Set<DemandeDevis>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration) =>
        configuration.Properties<decimal>().HavePrecision(14, 2);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<FicheCommerciale>(b =>
        {
            b.ToTable("fiches");
            b.Property(x => x.RaisonSociale).HasMaxLength(200);
            b.Property(x => x.CleDoublon).HasMaxLength(200);
            b.Property(x => x.Statut).HasMaxLength(20);
            b.Property(x => x.StatutProspect).HasMaxLength(20);
            b.Property(x => x.Source).HasMaxLength(40);
            b.Property(x => x.SourceDetail).HasMaxLength(200);
            b.Property(x => x.Segment).HasMaxLength(40);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.Property(x => x.Zone).HasMaxLength(100);
            b.Property(x => x.Adresse).HasMaxLength(300);
            b.Property(x => x.ContactNom).HasMaxLength(150);
            b.Property(x => x.ContactFonction).HasMaxLength(100);
            b.Property(x => x.Telephone).HasMaxLength(40);
            b.Property(x => x.Email).HasMaxLength(200);
            b.Property(x => x.Nature).HasMaxLength(20);
            b.Property(x => x.Ice).HasMaxLength(15);
            b.Property(x => x.Rc).HasMaxLength(40);
            b.Property(x => x.IdentifiantFiscal).HasMaxLength(40);
            b.Property(x => x.Patente).HasMaxLength(40);
            b.Property(x => x.Cin).HasMaxLength(20);
            b.Property(x => x.FormeJuridique).HasMaxLength(60);
            b.Property(x => x.RepresentantLegal).HasMaxLength(150);
            b.Property(x => x.ObjetSocial).HasMaxLength(500);
            b.Property(x => x.Banque).HasMaxLength(100);
            b.Property(x => x.ImportRef).HasMaxLength(100);
            b.HasIndex(x => x.PartenaireId).IsUnique().HasFilter("\"PartenaireId\" IS NOT NULL");
            // Deux prospects non rattachés ne portent pas le même nom normalisé (créations simultanées) ; une fiche rattachée est unique par partenaire,
            // et deux partenaires de même nom (permis par PROGIX, avec un avertissement) gardent chacun leur fiche.
            b.HasIndex(x => x.CleDoublon).IsUnique().HasFilter("\"PartenaireId\" IS NULL");
            b.HasIndex(x => x.Statut);
        });
        builder.Entity<ConditionsSociete>(b =>
        {
            b.ToTable("conditions_societe");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.CommercialNom).HasMaxLength(150);
            b.Property(x => x.CodeClient).HasMaxLength(40);
            b.Property(x => x.CodeTarifaire).HasMaxLength(40);
            b.Property(x => x.ModePaiement).HasMaxLength(60);
            b.Property(x => x.DelaiPaiement).HasMaxLength(60);
            b.Property(x => x.PlafondModalite).HasMaxLength(200);
            b.HasIndex(x => new { x.FicheId, x.Entite }).IsUnique();
            b.HasIndex(x => new { x.Entite, x.CodeClient }).IsUnique().HasFilter("\"CodeClient\" IS NOT NULL");
            b.HasIndex(x => new { x.Entite, x.CommercialId });
        });
        builder.Entity<HistoriquePortefeuille>(b =>
        {
            b.ToTable("historique_portefeuille");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.CommercialNom).HasMaxLength(150);
            b.HasIndex(x => new { x.FicheId, x.Entite, x.Du });
        });
        builder.Entity<RegionCommerciale>(b =>
        {
            b.ToTable("regions");
            b.Property(x => x.Nom).HasMaxLength(100);
            b.HasIndex(x => x.Nom).IsUnique();
        });
        builder.Entity<MembreEquipe>(b =>
        {
            b.ToTable("equipe");
            b.Property(x => x.Nom).HasMaxLength(150);
            b.Property(x => x.Initiales).HasMaxLength(6);
            b.HasIndex(x => x.UserId).IsUnique();
        });
        builder.Entity<ValeurListe>(b =>
        {
            b.ToTable("listes");
            b.Property(x => x.Type).HasMaxLength(30);
            b.Property(x => x.Code).HasMaxLength(60);
            b.Property(x => x.Libelle).HasMaxLength(150);
            b.Property(x => x.Activite).HasMaxLength(60);
            b.HasIndex(x => new { x.Type, x.Code }).IsUnique();
        });
        builder.Entity<ServiceReclamation>(b =>
        {
            b.ToTable("services_reclamation");
            b.Property(x => x.Code).HasMaxLength(60);
            b.Property(x => x.Libelle).HasMaxLength(150);
            b.HasIndex(x => x.Code).IsUnique();
        });
        builder.Entity<Concurrent>(b =>
        {
            b.ToTable("concurrents");
            b.Property(x => x.Nom).HasMaxLength(150);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.HasIndex(x => x.Nom).IsUnique();
        });
        builder.Entity<Affaire>(b =>
        {
            b.ToTable("affaires");
            b.Property(x => x.Code).HasMaxLength(20);
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.CommercialNom).HasMaxLength(150);
            b.Property(x => x.Projet).HasMaxLength(200);
            b.Property(x => x.TypeProjet).HasMaxLength(100);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.Property(x => x.Adresse).HasMaxLength(300);
            b.Property(x => x.Source).HasMaxLength(40);
            b.Property(x => x.Statut).HasMaxLength(20);
            b.Property(x => x.ObservationsMarche).HasMaxLength(2000);
            b.Property(x => x.DecideurNom).HasMaxLength(150);
            b.Property(x => x.DecideurFonction).HasMaxLength(100);
            b.Property(x => x.DecideurTelephone).HasMaxLength(40);
            b.Property(x => x.DecideurEmail).HasMaxLength(200);
            b.Property(x => x.PlanArchiFormat).HasMaxLength(40);
            b.Property(x => x.PlanBAFormat).HasMaxLength(40);
            b.Property(x => x.DevisUnite).HasMaxLength(10);
            b.Property(x => x.TechnicienNom).HasMaxLength(150);
            b.Property(x => x.ProchaineAction).HasMaxLength(300);
            b.Property(x => x.MotifPerte).HasMaxLength(60);
            b.Property(x => x.MotifPerteDetail).HasMaxLength(500);
            b.Property(x => x.ProduitPerdu).HasMaxLength(150);
            b.Property(x => x.JustificatifPerte).HasMaxLength(500);
            b.Property(x => x.ObservationsTC).HasMaxLength(2000);
            b.HasIndex(x => new { x.Entite, x.Code }).IsUnique();
            b.HasIndex(x => new { x.Entite, x.Statut });
            b.HasIndex(x => x.CommercialId);
            b.HasIndex(x => x.FicheId);
            b.HasIndex(x => x.TechnicienId);
        });
        builder.Entity<LienAffaire>(b =>
        {
            b.ToTable("liens_affaire");
            b.Property(x => x.Type).HasMaxLength(30);
            b.Property(x => x.Numero).HasMaxLength(40);
            b.Property(x => x.Libelle).HasMaxLength(200);
            b.Property(x => x.LiePar).HasMaxLength(150);
            b.HasIndex(x => new { x.Type, x.CibleId }).IsUnique();
            b.HasIndex(x => x.AffaireId);
        });
        builder.Entity<ActiviteCommerciale>(b =>
        {
            b.ToTable("activites");
            b.Property(x => x.Type).HasMaxLength(30);
            b.Property(x => x.Contenu).HasMaxLength(4000);
            b.Property(x => x.AuteurNom).HasMaxLength(150);
            b.HasIndex(x => x.AffaireId);
            b.HasIndex(x => x.FicheId);
        });
        builder.Entity<LivraisonPrevue>(b =>
        {
            b.ToTable("livraisons_prevues");
            b.HasIndex(x => new { x.AffaireId, x.Annee, x.Mois }).IsUnique();
        });
        builder.Entity<Reclamation>(b =>
        {
            b.ToTable("reclamations");
            b.Property(x => x.Numero).HasMaxLength(20);
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.PieceType).HasMaxLength(20);
            b.Property(x => x.Projet).HasMaxLength(200);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.Property(x => x.Description).HasMaxLength(4000);
            b.Property(x => x.Support).HasMaxLength(20);
            b.Property(x => x.Origine).HasMaxLength(20);
            b.Property(x => x.NatureAutre).HasMaxLength(300);
            b.Property(x => x.Etape).HasMaxLength(20);
            b.Property(x => x.EnregistreeParNom).HasMaxLength(150);
            b.Property(x => x.ServiceCode).HasMaxLength(60);
            b.Property(x => x.ResponsableNom).HasMaxLength(150);
            b.Property(x => x.Delai).HasMaxLength(20);
            b.Property(x => x.TypeTraitement).HasMaxLength(20);
            b.Property(x => x.TypeTraitementAutre).HasMaxLength(300);
            b.Property(x => x.ActionMenee).HasMaxLength(4000);
            b.Property(x => x.VerificationResultat).HasMaxLength(20);
            b.Property(x => x.VerificationCommentaire).HasMaxLength(2000);
            b.Property(x => x.AnalyseCommentaire).HasMaxLength(4000);
            b.Property(x => x.FicheProgresNumero).HasMaxLength(40);
            b.HasIndex(x => new { x.Entite, x.Numero }).IsUnique();
            b.HasIndex(x => new { x.Etape, x.Echeance });
            b.HasIndex(x => x.FicheId);
            b.HasIndex(x => x.ResponsableId);
        });
        builder.Entity<DemandePlafond>(b =>
        {
            b.ToTable("demandes_plafond");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.DemandeurNom).HasMaxLength(150);
            b.Property(x => x.ModaliteDemandee).HasMaxLength(200);
            b.Property(x => x.Garantie).HasMaxLength(30);
            b.Property(x => x.GarantieDetail).HasMaxLength(500);
            b.Property(x => x.Motif).HasMaxLength(1000);
            b.Property(x => x.Statut).HasMaxLength(20);
            b.Property(x => x.AvisDC).HasMaxLength(2000);
            b.Property(x => x.ModaliteAccordee).HasMaxLength(200);
            b.Property(x => x.AvisDCParNom).HasMaxLength(150);
            b.Property(x => x.DecisionParNom).HasMaxLength(150);
            b.Property(x => x.Conditions).HasMaxLength(2000);
            b.HasIndex(x => new { x.FicheId, x.Entite });
            b.HasIndex(x => x.Statut);
        });
        builder.Entity<OuvertureCompte>(b =>
        {
            b.ToTable("ouvertures_compte");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.Etape).HasMaxLength(30);
            b.Property(x => x.DemandeParNom).HasMaxLength(150);
            b.Property(x => x.ValidationParNom).HasMaxLength(150);
            b.Property(x => x.RevueParNom).HasMaxLength(150);
            b.Property(x => x.SaisieParNom).HasMaxLength(150);
            b.Property(x => x.Commentaire).HasMaxLength(2000);
            b.HasIndex(x => new { x.FicheId, x.Entite }).IsUnique();
            b.HasIndex(x => x.Etape);
        });
        builder.Entity<Objectif>(b =>
        {
            b.ToTable("objectifs");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.HasIndex(x => new { x.CommercialId, x.Entite, x.Annee }).IsUnique();
        });
        builder.Entity<CaPrevu>(b =>
        {
            b.ToTable("ca_prevu");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.HasIndex(x => new { x.RegionId, x.Entite, x.Annee, x.Mois, x.Decade }).IsUnique();
        });
        builder.Entity<CaHistorique>(b =>
        {
            b.ToTable("ca_historique");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.ImportePar).HasMaxLength(150);
            b.HasIndex(x => new { x.PartenaireId, x.Entite, x.Annee }).IsUnique();
        });
        builder.Entity<PhotoBalance>(b =>
        {
            b.ToTable("photos_balance");
            b.Property(x => x.Entite).HasMaxLength(10);
            b.HasIndex(x => new { x.DateSituation, x.Entite, x.PartenaireId }).IsUnique();
        });
        builder.Entity<SuiviImpaye>(b =>
        {
            b.ToTable("suivis_impayes");
            b.Property(x => x.Source).HasMaxLength(20);
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.Commentaire).HasMaxLength(2000);
            b.Property(x => x.ParNom).HasMaxLength(150);
            b.HasIndex(x => new { x.Source, x.EncaissementId });
        });
        builder.Entity<AvisCommercial>(b =>
        {
            b.ToTable("avis");
            b.Property(x => x.Genre).HasMaxLength(20);
            b.Property(x => x.Titre).HasMaxLength(200);
            b.Property(x => x.Texte).HasMaxLength(1000);
            b.Property(x => x.Lien).HasMaxLength(300);
            b.Property(x => x.Par).HasMaxLength(150);
            b.HasIndex(x => new { x.UserId, x.Lu, x.CreatedAt });
        });
        builder.Entity<DemandeDevis>(b =>
        {
            b.ToTable("demandes_devis");
            b.Property(x => x.Code).HasMaxLength(20);
            b.Property(x => x.Entite).HasMaxLength(10);
            b.Property(x => x.CommercialNom).HasMaxLength(150);
            b.Property(x => x.CreeParNom).HasMaxLength(150);
            b.Property(x => x.Libelle).HasMaxLength(200);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.Property(x => x.TypeConstruction).HasMaxLength(60);
            b.Property(x => x.Note).HasMaxLength(2000);
            b.Property(x => x.Statut).HasMaxLength(20);
            b.Property(x => x.DecideParNom).HasMaxLength(150);
            b.Property(x => x.MotifAnnulation).HasMaxLength(1000);
            b.Property(x => x.ActiviteProjet).HasMaxLength(60);
            b.Property(x => x.IngenieurDevisNom).HasMaxLength(150);
            b.Property(x => x.IngenieurExecutionNom).HasMaxLength(150);
            b.Property(x => x.ProjetCode).HasMaxLength(40);
            b.Property(x => x.DevisNumero).HasMaxLength(40);
            b.OwnsMany(x => x.Estimations, e => e.ToJson());
            // Numérotation par société et par an : le même code existe chez les deux sociétés, comme pour les affaires.
            b.HasIndex(x => new { x.Entite, x.Code }).IsUnique();
            b.HasIndex(x => new { x.Statut, x.Entite });
            b.HasIndex(x => x.CommercialId);
            b.HasIndex(x => x.FicheId);
        });
        builder.Entity<ParametreCommercial>(b =>
        {
            b.ToTable("parametres");
            b.HasKey(x => x.Cle);
            b.Property(x => x.Cle).HasMaxLength(60);
            b.Property(x => x.Valeur).HasMaxLength(500);
        });
        builder.Entity<CompteurCommercial>(b =>
        {
            b.ToTable("compteurs");
            b.HasKey(x => x.Cle);
            b.Property(x => x.Cle).HasMaxLength(60);
        });
    }

    /// <summary>Numéro suivant pour une clé (type:entité:année), atomique.</summary>
    public async Task<int> NumeroSuivantAsync(string cle, CancellationToken ct = default)
    {
        var r = await Database.SqlQuery<int>($"""
            INSERT INTO commercial.compteurs ("Cle", "Valeur") VALUES ({cle}, 1)
            ON CONFLICT ("Cle") DO UPDATE SET "Valeur" = commercial.compteurs."Valeur" + 1
            RETURNING "Valeur"
            """).ToListAsync(ct);
        return r[0];
    }
}

public class CommercialDbContextFactory : IDesignTimeDbContextFactory<CommercialDbContext>
{
    public CommercialDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", CommercialDbContext.Schema))
            .Options);
}
