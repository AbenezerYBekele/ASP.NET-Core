using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Project>(project =>
        {
            // NOCASE makes the uniqueness check and the unique index agree that
            // "Website" and "website" are the same name.
            project.Property(p => p.Name).HasMaxLength(Project.NameMaxLength).UseCollation("NOCASE");
            project.Property(p => p.Description).HasMaxLength(Project.DescriptionMaxLength);
            project.HasIndex(p => new { p.OwnerId, p.Name }).IsUnique();

            // Deleting an account deletes its projects.
            project.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(p => p.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TaskItem>(task =>
        {
            task.ToTable("Tasks");
            task.Property(t => t.Title).HasMaxLength(TaskItem.TitleMaxLength);
            task.Property(t => t.Description).HasMaxLength(TaskItem.DescriptionMaxLength);
            task.HasIndex(t => new { t.ProjectId, t.Status });

            // Deleting a project deletes its tasks.
            task.HasOne(t => t.Project)
                .WithMany(p => p.Tasks)
                .HasForeignKey(t => t.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
