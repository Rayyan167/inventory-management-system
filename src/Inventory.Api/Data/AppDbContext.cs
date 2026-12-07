using Inventory.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Data;

/// <summary>
/// The EF Core "unit of work": one instance per HTTP request. Each DbSet is a table.
/// OnModelCreating describes the database schema (lengths, indexes, relationships, constraints)
/// and is what "dotnet ef migrations add" reads to generate the SQL migration.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ---------- Category ----------
        modelBuilder.Entity<Category>(entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(100).IsRequired();
            entity.Property(c => c.Description).HasMaxLength(500);

            // Two categories with the same name would be confusing in the dropdowns.
            entity.HasIndex(c => c.Name).IsUnique();
        });

        // ---------- Product ----------
        modelBuilder.Entity<Product>(entity =>
        {
            entity.Property(p => p.Name).HasMaxLength(150).IsRequired();
            entity.Property(p => p.Sku).HasMaxLength(50).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(1000);

            // numeric(18,2): up to 16 digits before the decimal point and exactly 2 after.
            entity.Property(p => p.UnitPrice).HasPrecision(18, 2);

            // The database itself guarantees that no two products share a SKU,
            // even if two requests try to create the same SKU at the same moment.
            entity.HasIndex(p => p.Sku).IsUnique();

            // Speeds up filtering by category and sorting by name.
            entity.HasIndex(p => p.CategoryId);
            entity.HasIndex(p => p.Name);

            // Optimistic concurrency: map Version to PostgreSQL's system column "xmin" (see Product.Version).
            entity.Property(p => p.Version).IsRowVersion();

            // Last line of defence: even a bug in our C# code (or a manual SQL statement)
            // cannot store negative stock, a negative price or a negative threshold.
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_Products_StockQuantity_NonNegative", "\"StockQuantity\" >= 0");
                table.HasCheckConstraint("CK_Products_UnitPrice_NonNegative", "\"UnitPrice\" >= 0");
                table.HasCheckConstraint("CK_Products_MinimumStockThreshold_NonNegative", "\"MinimumStockThreshold\" >= 0");
            });

            // Restrict = the database refuses to delete a category that still has products.
            // (Cascade would silently delete all of its products - and their stock history - too.)
            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ---------- StockMovement ----------
        modelBuilder.Entity<StockMovement>(entity =>
        {
            // Store the enum as text: "StockIn" / "StockOut".
            entity.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
            entity.Property(m => m.Note).HasMaxLength(500);

            // The history page asks for "movements of product X, newest first",
            // so one composite index serves both the WHERE and the ORDER BY.
            entity.HasIndex(m => new { m.ProductId, m.CreatedAt });

            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_StockMovements_Quantity_Positive", "\"Quantity\" > 0");
                table.HasCheckConstraint("CK_StockMovements_NewQuantity_NonNegative", "\"NewQuantity\" >= 0");
            });

            // DELIBERATE DECISION: Restrict, not Cascade.
            // Stock movements are an audit trail. Deleting a product must never silently erase
            // the record of what happened to its stock, so a product that has any movements
            // cannot be deleted (ProductService returns 409 Conflict with an explanation).
            entity.HasOne(m => m.Product)
                .WithMany(p => p.StockMovements)
                .HasForeignKey(m => m.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
