using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> Members => Set<ProjectMember>();
    public DbSet<Phase> Phases => Set<Phase>();
    public DbSet<Gate> Gates => Set<Gate>();
    public DbSet<GateCriterion> GateCriteria => Set<GateCriterion>();
    public DbSet<BoardColumn> Columns => Set<BoardColumn>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<Label> Labels => Set<Label>();
    public DbSet<WorkItemLabel> WorkItemLabels => Set<WorkItemLabel>();
    public DbSet<ItemTransition> Transitions => Set<ItemTransition>();
    public DbSet<Dependency> Dependencies => Set<Dependency>();
    public DbSet<Sprint> Sprints => Set<Sprint>();
    public DbSet<Baseline> Baselines => Set<Baseline>();
    public DbSet<BaselineItem> BaselineItems => Set<BaselineItem>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<PhaseAllocation> Allocations => Set<PhaseAllocation>();
    public DbSet<Absence> Absences => Set<Absence>();
    public DbSet<CompanyDayOff> DaysOff => Set<CompanyDayOff>();
    public DbSet<WorkItemLink> ItemLinks => Set<WorkItemLink>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<CatalogItem> CatalogItems => Set<CatalogItem>();
    public DbSet<CatalogKit> CatalogKits => Set<CatalogKit>();
    public DbSet<CatalogKitLine> CatalogKitLines => Set<CatalogKitLine>();
    public DbSet<CostItem> CostItems => Set<CostItem>();
    public DbSet<Risk> Risks => Set<Risk>();

    /// <summary>
    /// SQLite nie pilnuje długości kolumn tekstowych, więc limity z modelu sprawdzamy przed każdym zapisem,
    /// niezależnie od tego, którym formularzem dane przyszły.
    /// </summary>
    public override Task<int> SaveChangesAsync(CancellationToken token = default)
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var property in entry.Properties)
                if (property.CurrentValue is string text && text.Length > (property.Metadata.GetMaxLength() ?? Limits.LongText))
                    throw new DomainException($"Tekst „{text[..20]}…” jest za długi. Może mieć najwyżej {property.Metadata.GetMaxLength() ?? Limits.LongText} znaków.");
        }
        return base.SaveChangesAsync(token);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<AppUser>(e =>
        {
            Key(e);
            e.Property(u => u.Email).HasMaxLength(256);
            e.Property(u => u.NormalizedEmail).HasMaxLength(256);
            e.Property(u => u.DisplayName).HasMaxLength(120);
            e.HasIndex(u => u.NormalizedEmail).IsUnique();
            e.Ignore(u => u.Initials);
        });
        model.Entity<Project>(e =>
        {
            Key(e);
            e.Property(p => p.Code).HasMaxLength(12);
            e.Property(p => p.Name).HasMaxLength(160);
            e.Property(p => p.Budget).HasPrecision(14, 2);
            e.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.Priority).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(p => p.Code).IsUnique();
            e.Ignore(p => p.Today);
            e.Ignore(p => p.Approach);
        });
        model.Entity<ProjectMember>(e =>
        {
            Key(e);
            e.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(m => new { m.ProjectId, m.UserId }).IsUnique();
        });
        model.Entity<Phase>(e =>
        {
            Key(e);
            e.Property(p => p.Name).HasMaxLength(120);
            e.Property(p => p.Mode).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(p => p.Gate).WithOne(g => g.Phase).HasForeignKey<Gate>(g => g.PhaseId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("CK_Phases_Values",
                "\"SprintLengthDays\" > 0 AND \"VelocityWindow\" > 0 AND \"InitialVelocity\" >= 0 AND \"PlannedEffort\" >= 0"));
        });
        model.Entity<Gate>(e =>
        {
            Key(e);
            e.Property(g => g.Decision).HasConversion<string>().HasMaxLength(20);
            e.Ignore(g => g.IsPassed);
        });
        model.Entity<GateCriterion>(e => { Key(e); e.Property(c => c.Text).HasMaxLength(300); });
        model.Entity<BoardColumn>(e =>
        {
            Key(e);
            e.Property(c => c.Name).HasMaxLength(60);
            e.Property(c => c.Category).HasConversion<string>().HasMaxLength(20);
        });
        model.Entity<WorkItem>(e =>
        {
            Key(e);
            e.Property(w => w.Title).HasMaxLength(250);
            e.Property(w => w.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(w => w.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(w => w.Version).IsConcurrencyToken();
            e.Ignore(w => w.IsWaterfall);
            e.Ignore(w => w.IsBacklogItem);
            e.HasOne(w => w.Parent).WithMany().HasForeignKey(w => w.ParentId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(w => w.Sprint).WithMany().HasForeignKey(w => w.SprintId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(w => w.Column).WithMany().HasForeignKey(w => w.ColumnId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(w => w.Phase).WithMany().HasForeignKey(w => w.PhaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(w => w.Project).WithMany().HasForeignKey(w => w.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(w => new { w.ProjectId, w.Number }).IsUnique();
            e.HasIndex(w => new { w.PhaseId, w.Position });
            e.HasIndex(w => w.PhaseId).IsUnique().HasFilter("\"Type\" = 'AgileBlock'").HasDatabaseName("UX_WorkItems_AgileBlock");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_WorkItems_Values",
                    "\"PercentComplete\" BETWEEN 0 AND 100 AND \"DurationDays\" >= 0 AND \"EstimateHours\" >= 0 AND (\"StoryPoints\" IS NULL OR \"StoryPoints\" >= 0)");
                t.HasCheckConstraint("CK_WorkItems_Points", "\"StoryPoints\" IS NULL OR \"Type\" IN ('Story', 'Bug')");
                t.HasCheckConstraint("CK_WorkItems_Milestone", "\"Type\" <> 'Milestone' OR \"DurationDays\" = 0");
            });
        });
        model.Entity<Comment>(e =>
        {
            Key(e);
            e.Property(c => c.Text).HasMaxLength(4000);
            e.HasOne(c => c.Author).WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ChecklistItem>(e => { Key(e); e.Property(c => c.Text).HasMaxLength(300); });
        model.Entity<Label>(e =>
        {
            Key(e);
            e.Property(l => l.Name).HasMaxLength(40);
            e.HasIndex(l => new { l.ProjectId, l.Name }).IsUnique();
        });
        model.Entity<WorkItemLabel>(e => { Key(e); e.HasIndex(l => new { l.WorkItemId, l.LabelId }).IsUnique(); });
        model.Entity<ItemTransition>(e => { Key(e); e.HasIndex(t => new { t.WorkItemId, t.At }); });
        model.Entity<Dependency>(e =>
        {
            Key(e);
            e.Property(d => d.Type).HasConversion<string>().HasMaxLength(2);
            e.HasOne(d => d.Predecessor).WithMany().HasForeignKey(d => d.PredecessorId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(d => d.Successor).WithMany().HasForeignKey(d => d.SuccessorId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(d => new { d.PredecessorId, d.SuccessorId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Dependencies_NotSelf", "\"PredecessorId\" <> \"SuccessorId\""));
        });
        model.Entity<Sprint>(e =>
        {
            Key(e);
            e.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(s => s.Goal).HasMaxLength(300);
            e.HasIndex(s => new { s.PhaseId, s.Number }).IsUnique();
            e.HasIndex(s => s.PhaseId).IsUnique().HasFilter("\"Status\" = 'Active'").HasDatabaseName("UX_Sprints_Active");
            e.ToTable(t => t.HasCheckConstraint("CK_Sprints_Dates", "\"EndDate\" >= \"StartDate\""));
        });
        model.Entity<Baseline>(e => { Key(e); e.Property(b => b.Name).HasMaxLength(120); });
        model.Entity<BaselineItem>(e => Key(e));
        model.Entity<Assignment>(e => { Key(e); e.HasIndex(a => new { a.WorkItemId, a.UserId }).IsUnique(); });
        model.Entity<PhaseAllocation>(e =>
        {
            Key(e);
            e.HasIndex(a => new { a.PhaseId, a.UserId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Allocations_Percent", "\"Percent\" BETWEEN 1 AND 100"));
        });
        model.Entity<Absence>(e => Key(e));
        model.Entity<CompanyDayOff>(e => { Key(e); e.Property(d => d.Name).HasMaxLength(120); e.HasIndex(d => d.Day).IsUnique(); });
        model.Entity<WorkItemLink>(e =>
        {
            Key(e);
            e.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasOne(l => l.Source).WithMany().HasForeignKey(l => l.SourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(l => l.Target).WithMany().HasForeignKey(l => l.TargetId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(l => new { l.SourceId, l.TargetId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_ItemLinks_NotSelf", "\"SourceId\" <> \"TargetId\""));
        });
        model.Entity<Attachment>(e =>
        {
            Key(e);
            e.Property(a => a.FileName).HasMaxLength(200);
            e.Property(a => a.StoredName).HasMaxLength(32);
            e.HasOne(a => a.WorkItem).WithMany().HasForeignKey(a => a.WorkItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.UploadedBy).WithMany().HasForeignKey(a => a.UploadedById).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Notification>(e =>
        {
            Key(e);
            e.Property(n => n.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(n => n.Text).HasMaxLength(500);
            e.HasOne(n => n.WorkItem).WithMany().HasForeignKey(n => n.WorkItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(n => new { n.UserId, n.CreatedAt });
        });
        model.Entity<AuditEvent>(e =>
        {
            Key(e);
            e.Property(a => a.ActorName).HasMaxLength(120);
            e.Property(a => a.Action).HasMaxLength(1000);
            e.HasIndex(a => new { a.ProjectId, a.At });
            e.HasIndex(a => new { a.EntityId, a.At });
        });
        model.Entity<CatalogItem>(e =>
        {
            Key(e);
            e.Property(c => c.Code).HasMaxLength(40);
            e.Property(c => c.Name).HasMaxLength(200);
            e.Property(c => c.Category).HasMaxLength(60);
            e.Property(c => c.Unit).HasMaxLength(12);
            e.Property(c => c.Supplier).HasMaxLength(120);
            e.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.UnitPrice).HasPrecision(14, 2);
            e.HasIndex(c => c.Code).IsUnique();
        });
        model.Entity<CatalogKit>(e =>
        {
            Key(e);
            e.Property(k => k.Name).HasMaxLength(160);
            e.Property(k => k.Description).HasMaxLength(1000);
        });
        model.Entity<CatalogKitLine>(e =>
        {
            Key(e);
            e.Property(l => l.Quantity).HasPrecision(14, 3);
            e.HasOne(l => l.Kit).WithMany(k => k.Lines).HasForeignKey(l => l.KitId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(l => l.CatalogItem).WithMany().HasForeignKey(l => l.CatalogItemId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(l => new { l.KitId, l.CatalogItemId }).IsUnique();
        });
        model.Entity<CostItem>(e =>
        {
            Key(e);
            e.Property(c => c.Code).HasMaxLength(40);
            e.Property(c => c.Name).HasMaxLength(200);
            e.Property(c => c.Unit).HasMaxLength(12);
            e.Property(c => c.Group).HasMaxLength(160);
            e.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Quantity).HasPrecision(14, 3);
            e.Property(c => c.UnitPrice).HasPrecision(14, 2);
            e.Ignore(c => c.Amount);
            e.HasOne(c => c.Project).WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Phase).WithMany().HasForeignKey(c => c.PhaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.WorkItem).WithMany().HasForeignKey(c => c.WorkItemId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(c => c.CatalogItem).WithMany().HasForeignKey(c => c.CatalogItemId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(c => new { c.ProjectId, c.PhaseId });
        });
        model.Entity<Risk>(e =>
        {
            Key(e);
            e.Property(r => r.Title).HasMaxLength(200);
            e.Property(r => r.Response).HasMaxLength(2000);
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.CostImpact).HasPrecision(14, 2);
            e.Ignore(r => r.Score);
            e.Ignore(r => r.Chance);
            e.Ignore(r => r.IsActive);
            e.Ignore(r => r.Exposure);
            e.Ignore(r => r.Level);
            e.HasOne(r => r.Project).WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Phase).WithMany().HasForeignKey(r => r.PhaseId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(r => r.Owner).WithMany().HasForeignKey(r => r.OwnerId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(r => new { r.ProjectId, r.Number }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Risks_Scale", "\"Probability\" BETWEEN 1 AND 5 AND \"Impact\" BETWEEN 1 AND 5"));
        });
    }

    // Identyfikatory nadaje aplikacja, a nie baza.
    private static void Key<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> e) where T : Entity
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).ValueGeneratedNever();
    }
}
