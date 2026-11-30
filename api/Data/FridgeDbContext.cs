using FridgeApi.Models;
using Microsoft.EntityFrameworkCore;

namespace FridgeApi.Data;

// Entity Framework Core connects the C# classes to the Azure SQL database.
// The tables themselves are created by the SQL scripts in api/Database (see DatabaseSetup), not by EF.
// If you change a table there, change the matching mapping here too.
public class FridgeDbContext(DbContextOptions<FridgeDbContext> options) : DbContext(options)
{
    public DbSet<FoodItem> FoodItems => Set<FoodItem>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();

    // Fridge tables live in their own "fridge" schema so they never clash with other apps' tables.
    // Exception: users and categories are in dbo, with a "FridgeTracker_" prefix on their names.
    public const string Schema = "fridge";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<FoodItem>(e =>
        {
            e.Property(i => i.Name).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("FridgeTracker_Users", "dbo");
            e.Property(u => u.Name).HasMaxLength(UserRules.MaxNameLength).IsRequired();
            e.Property(u => u.Phone).HasMaxLength(UserRules.MaxPhoneLength).IsRequired();
            e.Property(u => u.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.PasswordHash).IsRequired();
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.ToTable("FridgeTracker_Categories", "dbo");
            e.Property(c => c.Name).HasMaxLength(Models.Categories.MaxNameLength).IsRequired();
            e.HasIndex(c => c.Name).IsUnique();
        });
    }
}
