using LivingBank.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<Balance> Balances => Set<Balance>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<SyncLog> SyncLogs => Set<SyncLog>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<UserBankAccountAccess> UserBankAccountAccesses => Set<UserBankAccountAccess>();
    public DbSet<SyncSchedule> SyncSchedules => Set<SyncSchedule>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();
    public DbSet<BalanceAlertRule> BalanceAlertRules => Set<BalanceAlertRule>();
    public DbSet<DuplicateDismissal> DuplicateDismissals => Set<DuplicateDismissal>();
    public DbSet<PlannedItem> PlannedItems => Set<PlannedItem>();
    public DbSet<Budget> Budgets => Set<Budget>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<BankAccount>(e =>
        {
            e.HasIndex(x => x.EnableBankingAccountId).IsUnique();
            e.HasIndex(x => x.Iban);
            e.HasOne(x => x.Company).WithMany(c => c.BankAccounts).HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Company>(e =>
        {
            e.HasIndex(x => x.TaxId).IsUnique();
        });

        builder.Entity<Transaction>(e =>
        {
            e.HasIndex(x => new { x.BankAccountId, x.ExternalId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
        });

        builder.Entity<PlannedItem>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<int>();
            e.HasIndex(x => new { x.Status, x.DueDate });
            e.HasOne(x => x.BankAccount).WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Budget>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Category).HasMaxLength(100);
            e.HasIndex(x => new { x.CompanyId, x.Year, x.Month, x.Category }).IsUnique();
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DuplicateDismissal>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Counterparty).HasMaxLength(300);
            e.HasIndex(x => new { x.BankAccountId, x.BookingDate, x.Amount, x.Counterparty });
        });

        builder.Entity<CategoryRule>(e =>
        {
            e.HasIndex(x => new { x.IsActive, x.Priority });
        });

        builder.Entity<BalanceAlertRule>(e =>
        {
            e.HasKey(x => x.BankAccountId);
            e.Property(x => x.MinAmount).HasPrecision(18, 2);
            e.HasOne(x => x.BankAccount).WithOne().HasForeignKey<BalanceAlertRule>(x => x.BankAccountId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Balance>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasIndex(x => new { x.BankAccountId, x.ReferenceDate, x.BalanceType });
        });

        builder.Entity<SyncLog>(e =>
        {
            e.HasIndex(x => new { x.BankAccountId, x.SyncDate });
        });

        builder.Entity<UserBankAccountAccess>(e =>
        {
            e.HasKey(x => new { x.UserId, x.BankAccountId });
            e.HasOne(x => x.User).WithMany(u => u.BankAccountAccesses).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.BankAccount).WithMany(a => a.UserAccesses).HasForeignKey(x => x.BankAccountId);
        });

        builder.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.Timestamp);
        });

        builder.Entity<ErrorLog>(e =>
        {
            e.HasIndex(x => x.Timestamp);
        });

        builder.Entity<SyncSchedule>().HasData(new SyncSchedule
        {
            Id = 1,
            Time1 = new TimeOnly(6, 0),
            Time2 = new TimeOnly(12, 0),
            Time3 = new TimeOnly(18, 0),
            Time4 = new TimeOnly(23, 0),
            UpdatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
        });
    }
}
