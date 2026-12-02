using Microsoft.EntityFrameworkCore;
using StockScribe.Api.Domain;

namespace StockScribe.Api.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL (transactional data, ADR-0001). Names are snake_case via EFCore.NamingConventions;
/// mappings live in Configurations/.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<StockLot> StockLots => Set<StockLot>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    /// <summary>GRN-2026-0311 style numbers.</summary>
    public const string GoodsReceiptNumberSequence = "grn_number_seq";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        modelBuilder.HasSequence<long>(GoodsReceiptNumberSequence).StartsAt(300);
    }
}
