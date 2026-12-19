using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BadIdea.Server.Data;

public class ShopDb(DbContextOptions<ShopDb> options) : DbContext(options)
{
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<OrderStatus> OrderStatuses => Set<OrderStatus>();
    public DbSet<ProcessStatus> ProcessStatuses => Set<ProcessStatus>();
    public DbSet<Process> Processes => Set<Process>();
    public DbSet<OrderStatusTransition> OrderStatusTransitions => Set<OrderStatusTransition>();
    public DbSet<Shipping> Shippings => Set<Shipping>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Welder> Welders => Set<Welder>();
    public DbSet<Laser> Lasers => Set<Laser>();
    public DbSet<BrakeProfile> BrakeProfiles => Set<BrakeProfile>();
    public DbSet<BlastProfile> BlastProfiles => Set<BlastProfile>();
    public DbSet<WeldProfile> WeldProfiles => Set<WeldProfile>();
    public DbSet<TapToolingDetail> TapToolingDetails => Set<TapToolingDetail>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductProcess> ProductProcesses => Set<ProductProcess>();
    public DbSet<CutSheet> CutSheets => Set<CutSheet>();
    public DbSet<ProductOnSheet> ProductsOnSheets => Set<ProductOnSheet>();
    public DbSet<CutSheetFile> CutSheetFiles => Set<CutSheetFile>();
    public DbSet<BrakeContainer> BrakeContainers => Set<BrakeContainer>();
    public DbSet<FinishingContainer> FinishingContainers => Set<FinishingContainer>();
    public DbSet<WeldProfileForProduct> WeldProfilesForProducts => Set<WeldProfileForProduct>();
    public DbSet<WeldProfileSpec> WeldProfileSpecs => Set<WeldProfileSpec>();
    public DbSet<WeldContainer> WeldContainers => Set<WeldContainer>();
    public DbSet<TapToolingProfile> TapToolingProfiles => Set<TapToolingProfile>();
    public DbSet<TapToolingContainer> TapToolingContainers => Set<TapToolingContainer>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<SubJob> SubJobs => Set<SubJob>();
    public DbSet<SubJobTask> SubJobTasks => Set<SubJobTask>();
    public DbSet<TaskTime> TaskTimes => Set<TaskTime>();
    public DbSet<LaserRunRow> LaserRuns => Set<LaserRunRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Natural keys of the plan (UNIQUE in 04). They are also the targets of the references below.
        model.Entity<OrderStatus>().HasAlternateKey(x => x.StatusId);
        model.Entity<ProcessStatus>().HasAlternateKey(x => x.StatusId);
        model.Entity<Process>().HasAlternateKey(x => x.ProcessId);
        model.Entity<Shipping>().HasAlternateKey(x => x.ShippingId);
        model.Entity<Material>().HasAlternateKey(x => x.MaterialId);
        model.Entity<Welder>().HasAlternateKey(x => x.WelderId);
        model.Entity<Laser>().HasAlternateKey(x => x.LaserId);
        model.Entity<BrakeProfile>().HasAlternateKey(x => x.BrakeProfileId);
        model.Entity<BlastProfile>().HasAlternateKey(x => x.BlastProfileId);
        model.Entity<WeldProfile>().HasAlternateKey(x => x.WeldProfileId);
        model.Entity<TapToolingDetail>().HasAlternateKey(x => x.TapToolingId);
        model.Entity<Product>().HasAlternateKey(x => x.ProductId);
        model.Entity<CutSheet>().HasAlternateKey(x => x.CutSheetId);
        model.Entity<Job>().HasAlternateKey(x => x.JobId);
        model.Entity<SubJob>().HasAlternateKey(x => new { x.JobId, x.ProductId });
        model.Entity<SubJobTask>().HasAlternateKey(x => new { x.JobId, x.ProductId, x.ProcessId });
        model.Entity<ProductProcess>().HasAlternateKey(x => new { x.ProductId, x.ProcessId });
        model.Entity<ProductOnSheet>().HasAlternateKey(x => new { x.CutSheetId, x.ProductId });
        model.Entity<CutSheetFile>().HasAlternateKey(x => new { x.CutSheetId, x.LaserId });
        model.Entity<WeldProfileForProduct>().HasAlternateKey(x => new { x.ProductId, x.WeldProfileId });
        model.Entity<TapToolingProfile>().HasAlternateKey(x => new { x.ProductId, x.TapToolingId });
        model.Entity<OrderStatusTransition>().HasIndex(x => new { x.Screen, x.FromStatusId, x.ToStatusId }).IsUnique();

        Reference<OrderStatusTransition, OrderStatus>(x => x.FromStatusId, x => x.StatusId);
        Reference<OrderStatusTransition, OrderStatus>(x => x.ToStatusId, x => x.StatusId);
        Reference<Product, StoredFile>(x => x.ImageFileId, x => x.Id);
        Reference<Product, BrakeProfile>(x => x.BrakeProfileId, x => x.BrakeProfileId);
        Reference<Product, BlastProfile>(x => x.BlastProfileId, x => x.BlastProfileId);
        Reference<ProductProcess, Product>(x => x.ProductId, x => x.ProductId);
        Reference<ProductProcess, Process>(x => x.ProcessId, x => x.ProcessId);
        Reference<CutSheet, Material>(x => x.MaterialId, x => x.MaterialId);
        Reference<CutSheet, StoredFile>(x => x.ImageFileId, x => x.Id);
        Reference<ProductOnSheet, CutSheet>(x => x.CutSheetId, x => x.CutSheetId);
        Reference<ProductOnSheet, Product>(x => x.ProductId, x => x.ProductId);
        Reference<CutSheetFile, CutSheet>(x => x.CutSheetId, x => x.CutSheetId);
        Reference<CutSheetFile, Laser>(x => x.LaserId, x => x.LaserId);
        Reference<BrakeContainer, BrakeProfile>(x => x.BrakeProfileId, x => x.BrakeProfileId);
        Reference<BrakeContainer, StoredFile>(x => x.BrakeContainerFileId, x => x.Id);
        Reference<FinishingContainer, Product>(x => x.ProductId, x => x.ProductId);
        Reference<FinishingContainer, StoredFile>(x => x.ContainerFileId, x => x.Id);
        Reference<WeldProfileForProduct, Product>(x => x.ProductId, x => x.ProductId);
        Reference<WeldProfileForProduct, WeldProfile>(x => x.WeldProfileId, x => x.WeldProfileId);
        Reference<WeldProfileSpec, WeldProfile>(x => x.WeldProfileId, x => x.WeldProfileId);
        Reference<WeldProfileSpec, Welder>(x => x.WelderId, x => x.WelderId);
        Reference<WeldContainer, WeldProfile>(x => x.WeldProfileId, x => x.WeldProfileId);
        Reference<WeldContainer, StoredFile>(x => x.ImageFileId, x => x.Id);
        Reference<TapToolingProfile, Product>(x => x.ProductId, x => x.ProductId);
        Reference<TapToolingProfile, TapToolingDetail>(x => x.TapToolingId, x => x.TapToolingId);
        Reference<TapToolingContainer, TapToolingDetail>(x => x.TapToolingId, x => x.TapToolingId);
        Reference<TapToolingContainer, StoredFile>(x => x.ImageFileId, x => x.Id);
        Reference<Laser, Job>(x => x.JobInWork, x => x.JobId);
        Reference<Job, Product>(x => x.ProductId, x => x.ProductId);
        Reference<Job, OrderStatus>(x => x.JobStatusId, x => x.StatusId);
        Reference<Job, Shipping>(x => x.ShippingId, x => x.ShippingId);
        Reference<Job, CutSheet>(x => x.CutSheetId, x => x.CutSheetId);
        Reference<Job, Laser>(x => x.LaserId, x => x.LaserId);
        Reference<SubJob, Job>(x => x.JobId, x => x.JobId);
        Reference<SubJob, Product>(x => x.ProductId, x => x.ProductId);
        Reference<SubJobTask, SubJob>(x => new { x.JobId, x.ProductId }, x => new { x.JobId, x.ProductId });
        Reference<SubJobTask, Process>(x => x.ProcessId, x => x.ProcessId);
        Reference<SubJobTask, ProcessStatus>(x => x.TaskStatusId, x => x.StatusId);
        Reference<TaskTime, SubJobTask>(x => new { x.JobId, x.ProductId, x.ProcessId }, x => new { x.JobId, x.ProductId, x.ProcessId });
        Reference<TaskTime, AppUser>(x => x.RecordedByUserId, x => x.Id);
        Reference<LaserRunRow, Job>(x => x.JobId, x => x.JobId);
        Reference<LaserRunRow, Laser>(x => x.LaserId, x => x.LaserId);
        Reference<LaserRunRow, CutSheet>(x => x.CutSheetId, x => x.CutSheetId);
        Reference<LaserRunRow, AppUser>(x => x.RecordedByUserId, x => x.Id);

        // BR-REF-05. The plan left this check as a comment (OD-04-08); the issue makes it a rule.
        model.Entity<Job>().ToTable(t => t.HasCheckConstraint("job_priority_ck", "priority BETWEEN 1 AND 3"));

        // The partial unique indexes of the plan. They are the last defence of the guards: SQLite itself refuses
        // a second open run on a laser, a second open run of a job, a second open task on a line and a second
        // open time entry on a task.
        model.Entity<LaserRunRow>().HasIndex(x => x.JobId, "laser_task_times_one_open_per_job_uq")
            .IsUnique().HasFilter("time_stop IS NULL");
        model.Entity<LaserRunRow>().HasIndex(x => x.LaserId, "laser_task_times_one_open_per_laser_uq")
            .IsUnique().HasFilter("time_stop IS NULL AND laser_id IS NOT NULL");
        model.Entity<SubJobTask>().HasIndex(x => new { x.JobId, x.ProductId }, "sub_job_task_one_open_per_line_uq")
            .IsUnique().HasFilter("task_status_id IN ('Ready', 'In Work', 'Paused')");
        model.Entity<TaskTime>().HasIndex(x => new { x.JobId, x.ProductId, x.ProcessId }, "task_times_one_open_per_task_uq")
            .IsUnique().HasFilter("time_stop IS NULL");

        foreach (var entity in model.Model.GetEntityTypes())
        {
            var type = entity.ClrType;
            var table = type.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.Schema.TableAttribute), false)
                .Cast<System.ComponentModel.DataAnnotations.Schema.TableAttribute>().FirstOrDefault()?.Name;
            entity.SetTableName(table ?? Snake(type.Name));
            foreach (var property in entity.GetProperties())
                property.SetColumnName(Snake(property.Name));
            if (typeof(VersionedRow).IsAssignableFrom(type))
                entity.FindProperty(nameof(VersionedRow.RowVersion))!.IsConcurrencyToken = true;
        }

        void Reference<TChild, TParent>(Expression<Func<TChild, object?>> foreignKey, Expression<Func<TParent, object?>> principalKey)
            where TChild : class where TParent : class =>
            model.Entity<TChild>().HasOne<TParent>().WithMany()
                .HasForeignKey(foreignKey).HasPrincipalKey(principalKey).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>Does the work of the set_updated_at trigger in the plan: each update adds 1 to row_version.</summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<VersionedRow>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.CreatedAt = entry.Entity.UpdatedAt = now;
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.RowVersion++;
            }
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private static string Snake(string name) => JsonNamingPolicy.SnakeCaseLower.ConvertName(name);

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value.ToUniversalTime(),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
