using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Projets.Domain;

namespace Progix.Modules.Projets.Infrastructure;

public class ProjetsDbContext(DbContextOptions<ProjetsDbContext> options) : DbContext(options)
{
    public const string Schema = "projets";

    public DbSet<Projet> Projets => Set<Projet>();
    public DbSet<Compteur> Compteurs => Set<Compteur>();
    public DbSet<ProjetPartenaire> ProjetPartenaires => Set<ProjetPartenaire>();
    public DbSet<Dalle> Dalles => Set<Dalle>();
    public DbSet<VersionPlan> VersionsPlans => Set<VersionPlan>();
    public DbSet<RapportEcrasement> RapportsEcrasement => Set<RapportEcrasement>();
    public DbSet<ArticleStock> ArticlesStock => Set<ArticleStock>();
    public DbSet<MouvementStock> MouvementsStock => Set<MouvementStock>();
    public DbSet<Accessoire> Accessoires => Set<Accessoire>();
    public DbSet<NiveauDalle> Niveaux => Set<NiveauDalle>();
    public DbSet<TypeConstructionParam> TypesConstruction => Set<TypeConstructionParam>();
    public DbSet<Activite> Activites => Set<Activite>();
    public DbSet<EtapeActivite> EtapesActivite => Set<EtapeActivite>();
    public DbSet<EtapeZone> EtapesZone => Set<EtapeZone>();
    public DbSet<BesoinZone> BesoinsZone => Set<BesoinZone>();
    public DbSet<LotZone> LotsZone => Set<LotZone>();
    public DbSet<CommandeUsine> CommandesUsine => Set<CommandeUsine>();
    public DbSet<FicheInjection> FichesInjection => Set<FicheInjection>();
    public DbSet<FicheAutoControle> FichesAutoControle => Set<FicheAutoControle>();
    public DbSet<ParametresTension> ParametresTension => Set<ParametresTension>();
    public DbSet<ParametresCoulis> ParametresCoulis => Set<ParametresCoulis>();
    public DbSet<ParametresEvaluation> ParametresEvaluation => Set<ParametresEvaluation>();
    public DbSet<MesureTension> MesuresTension => Set<MesureTension>();
    public DbSet<FicheTension> FichesTension => Set<FicheTension>();
    public DbSet<EtapeDalle> Etapes => Set<EtapeDalle>();
    public DbSet<EtapeTrace> EtapeTraces => Set<EtapeTrace>();
    public DbSet<Affectation> Affectations => Set<Affectation>();
    public DbSet<Region> Regions => Set<Region>();
    public DbSet<MembreRegion> MembresRegion => Set<MembreRegion>();
    public DbSet<AffectationEtude> AffectationsEtude => Set<AffectationEtude>();
    public DbSet<AffectationExecution> AffectationsExecution => Set<AffectationExecution>();
    public DbSet<Remarque> Remarques => Set<Remarque>();
    public DbSet<RemarqueTrace> RemarqueTraces => Set<RemarqueTrace>();
    public DbSet<LectureRemarques> LecturesRemarques => Set<LectureRemarques>();
    public DbSet<RemarqueDalle> RemarquesDalles => Set<RemarqueDalle>();
    public DbSet<EnvoiBct> EnvoisBct => Set<EnvoiBct>();
    public DbSet<ControlePlans> ControlesPlans => Set<ControlePlans>();
    public DbSet<DemandePlanning> DemandesPlanning => Set<DemandePlanning>();
    public DbSet<IngenieurDemande> IngenieursDemandes => Set<IngenieurDemande>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<Projet>(b =>
        {
            b.ToTable("projets");
            b.Property(p => p.Code).HasMaxLength(20);
            b.HasIndex(p => p.Code).IsUnique();
            b.Property(p => p.Libelle).HasMaxLength(200);
            b.Property(p => p.Entite).HasMaxLength(5);
            b.Property(p => p.Activite).HasMaxLength(40).HasDefaultValue(Domain.Activites.PostTension);
            b.Property(p => p.DemarrageForcePar).HasMaxLength(200);
            b.Property(p => p.DemarrageForceMotif).HasMaxLength(500);
            b.HasIndex(p => p.Activite);
            b.Property(p => p.ProprietaireLibre).HasMaxLength(200);
            b.Property(p => p.Adresse).HasMaxLength(300);
            b.Property(p => p.Ville).HasMaxLength(100);
            b.Property(p => p.TypeConstruction).HasMaxLength(40);
            b.Property(p => p.CommercialNom).HasMaxLength(200);
            b.Property(p => p.Description).HasMaxLength(2000);
            b.Property(p => p.Statut).HasMaxLength(20);
            b.Property(p => p.BlocageMotif).HasMaxLength(500);
            b.Property(p => p.BlocagePar).HasMaxLength(200);
            b.Property(p => p.SuppressionMotif).HasMaxLength(500);
            b.Property(p => p.SuppressionPar).HasMaxLength(200);
            b.Property(p => p.CreePar).HasMaxLength(200);
            b.HasIndex(p => p.ClientId);
            b.HasIndex(p => new { p.Supprime, p.Statut });
        });
        builder.Entity<Dalle>(b =>
        {
            b.ToTable("dalles");
            b.Ignore(d => d.Suffixe);
            b.Property(d => d.FichiersValidesPar).HasMaxLength(200);
            b.Ignore(d => d.AncragesParTendon);
            b.Property(d => d.Bloc).HasMaxLength(60);
            b.Property(d => d.Immeuble).HasMaxLength(60);
            b.Property(d => d.Detail).HasMaxLength(200);
            b.Property(d => d.DessinateurNom).HasMaxLength(200);
            b.Property(d => d.ConformiteRemarque).HasMaxLength(500);
            b.Property(d => d.ConformitePar).HasMaxLength(200);
            b.Property(d => d.EtudeTermineePar).HasMaxLength(200);
            b.Property(d => d.Surface).HasPrecision(12, 2);
            b.OwnsOne(d => d.Adapt, a => { a.ToJson(); a.OwnsMany(x => x.Systemes); });
            b.OwnsOne(d => d.AdaptPreExecution, a => { a.ToJson(); a.OwnsMany(x => x.Systemes); });
            b.HasIndex(d => new { d.ProjetId, d.Numero }).IsUnique();
            b.HasOne<Projet>().WithMany().HasForeignKey(d => d.ProjetId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<RapportEcrasement>(b =>
        {
            b.ToTable("rapports_ecrasement");
            b.Property(r => r.Valeur).HasPrecision(7, 2);
            b.Property(r => r.Remarque).HasMaxLength(1000);
            b.Property(r => r.SaisiPar).HasMaxLength(200);
            b.HasIndex(r => new { r.DalleId, r.Numero }).IsUnique();
            b.HasOne<Dalle>().WithMany().HasForeignKey(r => r.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<VersionPlan>(b =>
        {
            b.ToTable("versions_plans");
            b.Property(v => v.Commentaire).HasMaxLength(1000);
            b.Property(v => v.CreePar).HasMaxLength(200);
            b.Property(v => v.Etat).HasMaxLength(20).HasDefaultValue(ExecutionDalle.EnCours);
            b.Property(v => v.TerminePar).HasMaxLength(200);
            b.Property(v => v.Surface).HasPrecision(12, 2);
            b.Property(v => v.DessinateursIds).HasMaxLength(400);
            b.Property(v => v.DessinateursNoms).HasMaxLength(1000);
            b.Property(v => v.RouvertPar).HasMaxLength(200);
            b.Property(v => v.ArretMotif).HasMaxLength(500);
            b.HasIndex(v => v.TermineLe);
            b.HasIndex(v => new { v.DalleId, v.Lettre }).IsUnique();
            b.HasOne<Dalle>().WithMany().HasForeignKey(v => v.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<EtapeDalle>(b =>
        {
            b.ToTable("etapes");
            b.Ignore(e => e.Terminee);
            b.Ignore(e => e.Validee);
            b.Ignore(e => e.Forcee);
            b.Property(e => e.ForceePar).HasMaxLength(200);
            b.Property(e => e.MotifForcage).HasMaxLength(500);
            b.Property(e => e.FaitPar).HasMaxLength(200);
            b.Property(e => e.Remarque).HasMaxLength(2000);
            b.Property(e => e.ValidationTechniquePar).HasMaxLength(200);
            b.Property(e => e.ValidationAdministrativePar).HasMaxLength(200);
            b.Property(e => e.ValidationChantierPar).HasMaxLength(200);
            b.HasIndex(e => new { e.DalleId, e.Numero }).IsUnique();
            b.HasOne<Dalle>().WithMany().HasForeignKey(e => e.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ArticleStock>(b =>
        {
            b.ToTable("articles_stock");
            b.Property(a => a.Entite).HasMaxLength(5);
            b.Property(a => a.Code).HasMaxLength(50);
            b.Property(a => a.StockInitial).HasPrecision(12, 2);
            b.Property(a => a.Seuil).HasPrecision(12, 2);
            b.HasIndex(a => new { a.Entite, a.Code }).IsUnique();
        });
        builder.Entity<MouvementStock>(b =>
        {
            b.ToTable("mouvements_stock");
            b.Property(m => m.Entite).HasMaxLength(5);
            b.Property(m => m.Code).HasMaxLength(50);
            b.Property(m => m.Sens).HasMaxLength(20);
            b.Property(m => m.Quantite).HasPrecision(12, 2);
            b.Property(m => m.Motif).HasMaxLength(300);
            b.Property(m => m.Par).HasMaxLength(200);
            b.HasIndex(m => new { m.Entite, m.Code });
        });
        builder.Entity<Accessoire>(b =>
        {
            b.ToTable("accessoires");
            b.Property(a => a.Libelle).HasMaxLength(100);
            b.Property(a => a.Unite).HasMaxLength(20);
        });
        builder.Entity<Activite>(b =>
        {
            b.ToTable("activites");
            b.Property(x => x.Code).HasMaxLength(40);
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Libelle).HasMaxLength(80);
            b.HasMany(x => x.Etapes).WithOne().HasForeignKey(e => e.ActiviteId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<EtapeActivite>(b =>
        {
            b.ToTable("etapes_activite");
            b.Property(x => x.Libelle).HasMaxLength(100);
            b.Property(x => x.Nature).HasMaxLength(20);
            b.Property(x => x.DocumentExige).HasMaxLength(120);
        });
        builder.Entity<EtapeZone>(b =>
        {
            b.ToTable("etapes_zone");
            b.Ignore(x => x.Fait);
            b.Ignore(x => x.Forcee);
            b.Property(x => x.ForceePar).HasMaxLength(200);
            b.Property(x => x.MotifForcage).HasMaxLength(500);
            b.Property(x => x.FaitPar).HasMaxLength(200);
            b.Property(x => x.Remarque).HasMaxLength(1000);
            b.HasIndex(x => new { x.DalleId, x.EtapeActiviteId }).IsUnique();
        });
        builder.Entity<BesoinZone>(b =>
        {
            b.ToTable("besoins_zone");
            b.Property(x => x.Designation).HasMaxLength(200);
            b.Property(x => x.Unite).HasMaxLength(20);
            b.Property(x => x.Quantite).HasPrecision(14, 4);
            b.HasIndex(x => new { x.DalleId, x.ArticleId }).IsUnique();
        });
        builder.Entity<LotZone>(b =>
        {
            b.ToTable("lots_zone");
            b.Property(x => x.NumeroLot).HasMaxLength(60);
            b.Property(x => x.Designation).HasMaxLength(200);
            b.Property(x => x.Unite).HasMaxLength(20);
            b.Property(x => x.Quantite).HasPrecision(14, 4);
            b.Property(x => x.Par).HasMaxLength(200);
            b.HasIndex(x => x.DalleId);
            b.HasIndex(x => x.LotId);
        });
        builder.Entity<TypeConstructionParam>(b =>
        {
            b.ToTable("types_construction");
            b.Property(t => t.Code).HasMaxLength(40);
            b.Property(t => t.Libelle).HasMaxLength(60);
            b.HasIndex(t => t.Code).IsUnique();
        });
        builder.Entity<NiveauDalle>(b =>
        {
            b.ToTable("niveaux");
            b.Property(n => n.Libelle).HasMaxLength(60);
            b.HasIndex(n => n.Valeur).IsUnique();
        });
        builder.Entity<CommandeUsine>(b =>
        {
            b.ToTable("commandes_usine");
            b.HasIndex(c => new { c.DalleId, c.Numero }).IsUnique();
            b.Property(c => c.Surface).HasPrecision(12, 2);
            b.Ignore(c => c.Consommee);
            b.Ignore(c => c.Annulee);
            b.Ignore(c => c.Modifiee);
            b.Property(c => c.AnnuleePar).HasMaxLength(200);
            b.Property(c => c.MotifAnnulation).HasMaxLength(500);
            b.OwnsMany(c => c.Modifications, m => m.ToJson());
            b.Property(c => c.SuiviPar).HasMaxLength(200);
            b.OwnsMany(c => c.Lignes, l => l.ToJson());
            b.OwnsMany(c => c.Accessoires, a => a.ToJson());
            b.HasOne<Dalle>().WithMany().HasForeignKey(c => c.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<FicheAutoControle>(b =>
        {
            b.ToTable("fiches_auto_controle");
            b.HasIndex(f => f.DalleId).IsUnique();
            b.Property(f => f.SaisiPar).HasMaxLength(200);
            b.OwnsMany(f => f.Points, p => p.ToJson());
        });
        builder.Entity<FicheInjection>(b =>
        {
            b.ToTable("fiches_injection");
            b.HasIndex(f => f.DalleId).IsUnique();
            b.Property(f => f.Malaxeur).HasMaxLength(100);
            b.Property(f => f.Pompe).HasMaxLength(100);
            b.Property(f => f.CimentType).HasMaxLength(100);
            b.Property(f => f.Eau).HasMaxLength(100);
            b.Property(f => f.AdjuvantType).HasMaxLength(100);
            b.Property(f => f.ClientNom).HasMaxLength(200);
            b.Property(f => f.SignePar).HasMaxLength(200);
            foreach (var p in new[] { nameof(FicheInjection.AirAmbiant), nameof(FicheInjection.CimentKg), nameof(FicheInjection.CimentTemperature),
                         nameof(FicheInjection.EauLitres), nameof(FicheInjection.AdjuvantGrammes) })
                b.Property(p).HasPrecision(8, 2);
            b.OwnsMany(f => f.Cables, c => c.ToJson());
            b.HasOne<Dalle>().WithMany().HasForeignKey(f => f.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<FicheTension>(b =>
        {
            b.ToTable("fiches_tension");
            b.HasIndex(f => f.DalleId).IsUnique();
            b.Property(f => f.ForceKn).HasPrecision(8, 2);
            b.Property(f => f.Cr).HasMaxLength(100);
            b.Property(f => f.Cmp).HasMaxLength(100);
        });
        builder.Entity<MesureTension>(b =>
        {
            b.ToTable("mesures_tension");
            b.Property(m => m.Cable).HasMaxLength(20);
            b.Property(m => m.Theorique).HasPrecision(8, 1);
            // Les deux premières lectures reprennent les colonnes de l'ancienne fiche (lecture initiale et finale).
            b.Property(m => m.A25).HasColumnName("LectureInitiale");
            b.Property(m => m.A100).HasColumnName("LectureFinale");
            b.Ignore(m => m.DeltaA); b.Ignore(m => m.DeltaB); b.Ignore(m => m.CoteBIncomplet); b.Ignore(m => m.Min); b.Ignore(m => m.Max); b.Ignore(m => m.Moyenne);
            b.Property(m => m.Longueur).HasPrecision(8, 2);
            foreach (var lecture in new[] { nameof(MesureTension.A25), nameof(MesureTension.A100), nameof(MesureTension.B25), nameof(MesureTension.B100) }) b.Property(lecture).HasPrecision(8, 1);
            b.HasIndex(m => m.DalleId);
            b.HasOne<Dalle>().WithMany().HasForeignKey(m => m.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ParametresEvaluation>(b =>
        {
            b.ToTable("parametres_evaluation");
            b.Property(x => x.Id).ValueGeneratedNever();
            foreach (var t in new[] { nameof(Domain.ParametresEvaluation.JoursParMois), nameof(Domain.ParametresEvaluation.JoursReference), nameof(Domain.ParametresEvaluation.SeuilExcellent),
                nameof(Domain.ParametresEvaluation.SeuilBon), nameof(Domain.ParametresEvaluation.SeuilMoyen), nameof(Domain.ParametresEvaluation.MoisMinimum),
                nameof(Domain.ParametresEvaluation.PoidsSurface), nameof(Domain.ParametresEvaluation.PoidsDossiers), nameof(Domain.ParametresEvaluation.ObjectifSurface),
                nameof(Domain.ParametresEvaluation.ObjectifDossiers) }) b.Property(t).HasPrecision(10, 3);
            b.Property(x => x.ModifiePar).HasMaxLength(200);
        });
        builder.Entity<ParametresCoulis>(b =>
        {
            b.ToTable("parametres_coulis");
            b.Property(x => x.Id).ValueGeneratedNever();
            foreach (var t in new[] { nameof(Domain.ParametresCoulis.CimentType), nameof(Domain.ParametresCoulis.Eau), nameof(Domain.ParametresCoulis.AdjuvantType) }) b.Property(t).HasMaxLength(100);
            b.Property(x => x.ModifiePar).HasMaxLength(200);
        });
        builder.Entity<ParametresTension>(b =>
        {
            b.ToTable("parametres_tension");
            b.Ignore(p => p.MmParMetre);
            b.Property(p => p.Id).ValueGeneratedNever();
            b.Property(p => p.ForceKn).HasPrecision(8, 2);
            b.Property(p => p.SectionMm2).HasPrecision(8, 2);
            b.Property(p => p.ModuleMpa).HasPrecision(10, 2);
            b.Property(p => p.PertesPct).HasPrecision(5, 2);
            b.Property(p => p.ModifiePar).HasMaxLength(200);
        });
        builder.Entity<EtapeTrace>(b =>
        {
            b.ToTable("etape_traces");
            b.Property(e => e.Motif).HasMaxLength(500);
            b.Property(e => e.Par).HasMaxLength(200);
            b.Property(e => e.Nature).HasMaxLength(20).HasDefaultValue(EtapeTrace.Deverrouillage);
            b.HasOne<Dalle>().WithMany().HasForeignKey(e => e.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<AffectationEtude>(b =>
        {
            b.ToTable("affectations_etude");
            b.Property(a => a.UserNom).HasMaxLength(200);
            b.Property(a => a.AffectePar).HasMaxLength(200);
            b.Property(a => a.RetirePar).HasMaxLength(200);
            b.HasIndex(a => new { a.DalleId, a.Fin });
            b.HasIndex(a => a.UserId);
            b.HasOne<Dalle>().WithMany().HasForeignKey(a => a.DalleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AffectationExecution>(b =>
        {
            b.ToTable("affectations_execution");
            b.Property(a => a.UserNom).HasMaxLength(200);
            b.Property(a => a.AffectePar).HasMaxLength(200);
            b.Property(a => a.RetirePar).HasMaxLength(200);
            b.HasIndex(a => new { a.DalleId, a.Fin });
            b.HasIndex(a => a.UserId);
            b.HasOne<Dalle>().WithMany().HasForeignKey(a => a.DalleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Affectation>(b =>
        {
            b.ToTable("affectations");
            b.Property(a => a.Fonction).HasMaxLength(20);
            b.Property(a => a.UserNom).HasMaxLength(200);
            b.HasIndex(a => new { a.ProjetId, a.Fonction });
            b.HasIndex(a => a.UserId);
            b.HasOne<Projet>().WithMany().HasForeignKey(a => a.ProjetId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Region>(b =>
        {
            b.ToTable("regions");
            b.Property(r => r.Nom).HasMaxLength(100);
            b.Property(r => r.ChefRegionNom).HasMaxLength(200);
            b.HasIndex(r => r.Nom).IsUnique();
        });
        builder.Entity<MembreRegion>(b =>
        {
            b.ToTable("regions_membres");
            b.Property(m => m.UserNom).HasMaxLength(200);
            // Un chef de chantier n'appartient qu'à une région.
            b.HasIndex(m => m.UserId).IsUnique();
            b.HasOne<Region>().WithMany().HasForeignKey(m => m.RegionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ProjetPartenaire>(b =>
        {
            b.ToTable("projet_partenaires");
            b.Property(x => x.Role).HasMaxLength(20);
            b.HasIndex(x => new { x.ProjetId, x.Role }).IsUnique();
            b.HasOne<Projet>().WithMany().HasForeignKey(x => x.ProjetId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Remarque>(b =>
        {
            b.ToTable("remarques");
            b.Property(x => x.Texte).HasMaxLength(4000);
            b.Property(x => x.AuteurNom).HasMaxLength(200);
            b.Property(x => x.AuteurRole).HasMaxLength(100);
            b.Property(x => x.ModifiePar).HasMaxLength(200);
            b.Property(x => x.SupprimePar).HasMaxLength(200);
            b.HasIndex(x => x.ProjetId);
            b.HasOne<Projet>().WithMany().HasForeignKey(x => x.ProjetId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Traces).WithOne().HasForeignKey(t => t.RemarqueId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<LectureRemarques>(b =>
        {
            b.ToTable("lectures_remarques");
            b.HasKey(x => new { x.ProjetId, x.UserId });
        });
        builder.Entity<RemarqueDalle>(b =>
        {
            b.ToTable("remarques_dalles");
            b.Property(x => x.Niveau).HasMaxLength(20);
            b.Property(x => x.Texte).HasMaxLength(RemarqueDalle.TexteMax);
            b.Property(x => x.AuteurNom).HasMaxLength(200);
            b.Property(x => x.AuteurRole).HasMaxLength(100);
            b.HasIndex(x => new { x.DalleId, x.Niveau });
            b.HasOne<Dalle>().WithMany().HasForeignKey(x => x.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<EnvoiBct>(b =>
        {
            b.ToTable("envois_bct");
            b.Ignore(x => x.EnAttente);
            b.Property(x => x.DeclarePar).HasMaxLength(200);
            b.Property(x => x.Reponse).HasMaxLength(20);
            b.Property(x => x.Motif).HasMaxLength(EnvoiBct.MotifMax);
            b.Property(x => x.ReponsePar).HasMaxLength(200);
            b.Property(x => x.AnnulePar).HasMaxLength(200);
            b.Property(x => x.AnnuleMotif).HasMaxLength(500);
            b.HasIndex(x => new { x.DalleId, x.Numero }).IsUnique();
            b.HasIndex(x => x.BordereauId);
            // Un seul envoi en attente de réponse à la fois par dalle.
            b.HasIndex(x => x.DalleId).IsUnique().HasFilter("\"Reponse\" IS NULL AND \"AnnuleLe\" IS NULL").HasDatabaseName("IX_envois_bct_en_attente");
            b.HasOne<Dalle>().WithMany().HasForeignKey(x => x.DalleId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ControlePlans>(b =>
        {
            b.ToTable("controles_plans");
            b.Property(x => x.Motif).HasMaxLength(ControlePlans.MotifMax);
            b.Property(x => x.Par).HasMaxLength(200);
            b.Property(x => x.Fichiers).HasMaxLength(64);
            b.HasIndex(x => x.DalleId);
            b.HasOne<Dalle>().WithMany().HasForeignKey(x => x.DalleId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<VersionPlan>().WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DemandePlanning>(b =>
        {
            b.ToTable("demandes_planning");
            b.Property(x => x.Libelle).HasMaxLength(DemandePlanning.LibelleMax);
            b.Property(x => x.Description).HasMaxLength(DemandePlanning.TexteMax);
            b.Property(x => x.Ville).HasMaxLength(100);
            b.Property(x => x.Client).HasMaxLength(200);
            b.Property(x => x.CommercialNom).HasMaxLength(200);
            b.Property(x => x.Entite).HasMaxLength(5);
            b.Property(x => x.Remarque).HasMaxLength(DemandePlanning.TexteMax);
            b.Property(x => x.Etat).HasMaxLength(20);
            foreach (var par in new[] { nameof(DemandePlanning.CreePar), nameof(DemandePlanning.CommencePar), nameof(DemandePlanning.EnvoyeePar),
                         nameof(DemandePlanning.AnnuleePar), nameof(DemandePlanning.TransformeePar) }) b.Property(par).HasMaxLength(200);
            b.Property(x => x.AnnulationMotif).HasMaxLength(DemandePlanning.MotifGardeMax);
            b.Property(x => x.DemandeDevisCode).HasMaxLength(20);
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => new { x.Etat, x.DateLimite });
            // Une ligne au plus par demande de devis.
            b.HasIndex(x => x.DemandeDevisId).IsUnique();
            // Une demande devient un seul projet, et un projet ne vient que d'une demande.
            b.HasIndex(x => x.ProjetId).IsUnique();
            b.HasOne<Projet>().WithMany().HasForeignKey(x => x.ProjetId).OnDelete(DeleteBehavior.SetNull);
            b.HasMany(x => x.Ingenieurs).WithOne().HasForeignKey(i => i.DemandeId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<IngenieurDemande>(b =>
        {
            b.ToTable("demandes_planning_ingenieurs");
            b.HasKey(x => new { x.DemandeId, x.UserId });
            b.Property(x => x.UserNom).HasMaxLength(200);
            b.Property(x => x.AffectePar).HasMaxLength(200);
            b.HasIndex(x => x.UserId);
        });
        builder.Entity<RemarqueTrace>(b =>
        {
            b.ToTable("remarque_traces");
            b.Property(x => x.Action).HasMaxLength(20);
            b.Property(x => x.AncienTexte).HasMaxLength(4000);
            b.Property(x => x.Par).HasMaxLength(200);
        });
        builder.Entity<Compteur>(b =>
        {
            b.ToTable("compteurs");
            b.HasKey(c => c.Cle);
            b.Property(c => c.Cle).HasMaxLength(40);
        });
    }

    /// <summary>Marque la messagerie d'un projet lue jusqu'à une date, sans jamais reculer.</summary>
    public Task MarquerLuAsync(Guid projetId, Guid userId, DateTime jusqua, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""
            INSERT INTO projets.lectures_remarques ("ProjetId", "UserId", "LuLe") VALUES ({projetId}, {userId}, {jusqua})
            ON CONFLICT ("ProjetId", "UserId") DO UPDATE SET "LuLe" = GREATEST(projets.lectures_remarques."LuLe", EXCLUDED."LuLe")
            """, ct);

    /// <summary>Verrouille des dalles jusqu'à la fin de la transaction : deux personnes ne déclarent pas le même envoi, ni deux réponses, en même temps.</summary>
    public Task VerrouillerDallesAsync(IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default)
    {
        var ids = dalleIds.ToArray();
        return Database.ExecuteSqlAsync($"""SELECT 1 FROM projets.dalles WHERE "Id" = ANY({ids}) ORDER BY "Id" FOR UPDATE""", ct);
    }

    /// <summary>Verrouille une demande du planning jusqu'à la fin de la transaction : deux clics ne créent pas deux projets.</summary>
    public Task VerrouillerDemandeAsync(Guid id, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""SELECT 1 FROM projets.demandes_planning WHERE "Id" = {id} FOR UPDATE""", ct);

    /// <summary>Une seule écriture à la fois pour la ligne d'une demande de devis, même si elle n'existe pas encore (création et reprise au même moment).</summary>
    public Task VerrouillerDemandeDevisAsync(Guid demandeDevisId, CancellationToken ct = default)
    {
        var cle = $"planning:{demandeDevisId}";
        return Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({cle}, 0))", ct);
    }

    /// <summary>Numéro suivant, attribué de façon atomique même en cas de créations simultanées.</summary>
    public async Task<int> NumeroSuivantAsync(string cle, CancellationToken ct = default)
    {
        var r = await Database.SqlQuery<int>($"""
            INSERT INTO projets.compteurs ("Cle", "Valeur") VALUES ({cle}, 1)
            ON CONFLICT ("Cle") DO UPDATE SET "Valeur" = projets.compteurs."Valeur" + 1
            RETURNING "Valeur"
            """).ToListAsync(ct);
        return r[0];
    }
}

public class ProjetsDbContextFactory : IDesignTimeDbContextFactory<ProjetsDbContext>
{
    public ProjetsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ProjetsDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", ProjetsDbContext.Schema))
            .Options);
}
