using Microsoft.EntityFrameworkCore;
using Sugarista.Domain.MultiTenancy;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Dedicated EF Core context for the SaaS Control Plane database (<c>sugarista_master</c>).
/// Completely isolated from <see cref="Data.ApplicationDbContext"/> so Sugarista's
/// 154 production tables remain untouched.
/// </summary>
public sealed class MasterDbContext : DbContext
{
    public MasterDbContext(DbContextOptions<MasterDbContext> options)
        : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantDomain> TenantDomains => Set<TenantDomain>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<TenantUsageWindow> TenantUsageWindows => Set<TenantUsageWindow>();
    public DbSet<SubscriptionInvoice> SubscriptionInvoices => Set<SubscriptionInvoice>();
    public DbSet<SuperAdminUser> SuperAdminUsers => Set<SuperAdminUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("Tenants");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Slug).HasMaxLength(64).IsRequired();
            entity.Property(t => t.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(t => t.DatabaseName).HasMaxLength(128).IsRequired();
            entity.Property(t => t.PrintAgentApiKey).HasMaxLength(128).IsRequired();
            entity.Property(t => t.OwnerContactPhone).HasMaxLength(32);
            entity.Property(t => t.Notes).HasMaxLength(1000);

            entity.HasIndex(t => t.Slug).IsUnique();
            entity.HasIndex(t => t.DatabaseName).IsUnique();
            entity.HasIndex(t => t.PrintAgentApiKey).IsUnique();
            entity.HasIndex(t => t.TenantType);
        });

        modelBuilder.Entity<TenantDomain>(entity =>
        {
            entity.ToTable("TenantDomains");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Hostname).HasMaxLength(255).IsRequired();

            entity.HasIndex(d => d.Hostname).IsUnique();
            entity.HasIndex(d => new { d.TenantId, d.IsPrimary });

            entity.HasOne(d => d.Tenant)
                .WithMany(t => t.Domains)
                .HasForeignKey(d => d.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SubscriptionPlan>(entity =>
        {
            entity.ToTable("SubscriptionPlans");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Code).HasMaxLength(64).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(160).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(1000);
            entity.Property(p => p.EnabledFeaturesJson).HasMaxLength(4000).IsRequired();

            entity.HasIndex(p => p.Code).IsUnique();
            entity.HasIndex(p => new { p.IsActive, p.DisplayOrder });
        });

        modelBuilder.Entity<TenantSubscription>(entity =>
        {
            entity.ToTable("TenantSubscriptions");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Notes).HasMaxLength(1000);

            entity.HasIndex(s => new { s.TenantId, s.Status });

            entity.HasOne(s => s.Tenant)
                .WithMany(t => t.Subscriptions)
                .HasForeignKey(s => s.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Plan)
                .WithMany()
                .HasForeignKey(s => s.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TenantUsageWindow>(entity =>
        {
            entity.ToTable("TenantUsageWindows");
            entity.HasKey(u => u.Id);

            entity.HasIndex(u => new { u.TenantId, u.WindowStartUtc }).IsUnique();

            entity.HasOne(u => u.Tenant)
                .WithMany(t => t.UsageWindows)
                .HasForeignKey(u => u.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SubscriptionInvoice>(entity =>
        {
            entity.ToTable("SubscriptionInvoices");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.GatewayName).HasMaxLength(64).IsRequired();
            entity.Property(i => i.Authority).HasMaxLength(128).IsRequired();
            entity.Property(i => i.RefId).HasMaxLength(128);

            entity.HasIndex(i => i.Authority).IsUnique();
            entity.HasIndex(i => new { i.TenantId, i.CreatedAtUtc });

            entity.HasOne(i => i.Tenant)
                .WithMany(t => t.Invoices)
                .HasForeignKey(i => i.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Plan)
                .WithMany()
                .HasForeignKey(i => i.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SuperAdminUser>(entity =>
        {
            entity.ToTable("SuperAdminUsers");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Username).HasMaxLength(64).IsRequired();
            entity.Property(u => u.DisplayName).HasMaxLength(160).IsRequired();
            entity.Property(u => u.PasswordHash).HasMaxLength(512).IsRequired();

            entity.HasIndex(u => u.Username).IsUnique();
        });
    }
}
