using Gastubis.Models;
using Microsoft.EntityFrameworkCore;

namespace Gastubis.Data;

public class GastubisDbContext : DbContext
{
    public GastubisDbContext(DbContextOptions<GastubisDbContext> options) : base(options)
    {
    }

    public DbSet<PersonIncome> People => Set<PersonIncome>();
    public DbSet<MonthlyPersonIncome> MonthlyPersonIncomes => Set<MonthlyPersonIncome>();
    public DbSet<SavedCategory> SavedCategories => Set<SavedCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<ExpenseItem> ExpenseItems => Set<ExpenseItem>();
    public DbSet<MonthlyShoot> MonthlyShoots => Set<MonthlyShoot>();
    public DbSet<SavingsGoal> SavingsGoals => Set<SavingsGoal>();
    public DbSet<SavingsContribution> SavingsContributions => Set<SavingsContribution>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MonthlyPersonIncome>()
            .HasIndex(m => new { m.PersonId, m.Year, m.Month })
            .IsUnique();

        modelBuilder.Entity<SavedCategory>()
            .HasIndex(c => c.Name)
            .IsUnique();

        modelBuilder.Entity<Expense>()
            .HasMany(e => e.Items)
            .WithOne()
            .HasForeignKey(i => i.ExpenseId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SavingsGoal>()
            .HasMany(s => s.Contributions)
            .WithOne()
            .HasForeignKey(c => c.SavingsGoalId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
