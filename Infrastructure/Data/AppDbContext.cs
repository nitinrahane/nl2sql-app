using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;

namespace Nl2Sql.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<DatabaseConfig> DatabaseConfigs { get; set; }
    public DbSet<SchemaSnapshot> SchemaSnapshots { get; set; }
    public DbSet<AuditEvent> AuditEvents { get; set; }
    public DbSet<LearningPreference> LearningPreferences { get; set; }
    public DbSet<BudgetLedger> BudgetLedgers { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DatabaseConfig>()
            .HasIndex(c => new { c.UserId, c.Id });

        modelBuilder.Entity<SchemaSnapshot>()
            .HasIndex(s => new { s.UserId, s.DatabaseConfigId })
            .IsUnique();

        modelBuilder.Entity<LearningPreference>()
            .HasIndex(p => new { p.UserId, p.DatabaseConfigId })
            .IsUnique();

        modelBuilder.Entity<BudgetLedger>()
            .HasIndex(b => new { b.UserId, b.Day })
            .IsUnique();

        modelBuilder.Entity<AuditEvent>()
            .HasIndex(a => new { a.UserId, a.CreatedAt });
    }
}
