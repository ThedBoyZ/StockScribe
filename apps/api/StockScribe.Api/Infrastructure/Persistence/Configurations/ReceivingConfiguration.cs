using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockScribe.Api.Domain;

namespace StockScribe.Api.Infrastructure.Persistence.Configurations;

internal sealed class PurchaseOrderAllocationConfiguration : IEntityTypeConfiguration<PurchaseOrderAllocation>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderAllocation> b)
    {
        b.ToTable("po_allocations", t =>
        {
            t.HasCheckConstraint("ck_po_allocations_qty_ordered_positive", "qty_ordered > 0");
            // Last line of defence against two receipts racing past the outstanding quantity.
            t.HasCheckConstraint("ck_po_allocations_not_over_received", "qty_received + qty_cancelled <= qty_ordered");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Ignore(x => x.Outstanding);
        b.HasIndex(x => new { x.PoLineId, x.BranchId }).IsUnique();
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> b)
    {
        b.ToTable("goods_receipts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Number).HasMaxLength(GoodsReceipt.NumberMaxLength).IsRequired();
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.PurchaseOrderId).HasColumnName("po_id");
        b.Property(x => x.IdempotencyKey).HasMaxLength(GoodsReceipt.IdempotencyKeyMaxLength).IsRequired();
        b.HasIndex(x => x.IdempotencyKey).IsUnique();

        b.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ReceivedBy).WithMany().HasForeignKey(x => x.ReceivedById).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> b)
    {
        b.ToTable("gr_lines", t => t.HasCheckConstraint("ck_gr_lines_qty_positive", "qty > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.GoodsReceiptId).HasColumnName("gr_id");
        b.Property(x => x.AllocationId).HasColumnName("po_allocation_id");
        b.Property(x => x.LotNo).HasMaxLength(StockLot.LotNoMaxLength).IsRequired();
        b.HasOne(x => x.Allocation).WithMany().HasForeignKey(x => x.AllocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.StockLot).WithMany().HasForeignKey(x => x.StockLotId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockLotConfiguration : IEntityTypeConfiguration<StockLot>
{
    public void Configure(EntityTypeBuilder<StockLot> b)
    {
        b.ToTable("stock_lots", t => t.HasCheckConstraint("ck_stock_lots_qty_not_negative", "qty_on_hand >= 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.LotNo).HasMaxLength(StockLot.LotNoMaxLength).IsRequired();
        b.Property(x => x.UnitCost).HasPrecision(12, 4);
        b.Property(x => x.Version).IsRowVersion();

        // Same lot received again adds to the existing row. NULLS NOT DISTINCT: lots without expiry collide too.
        b.HasIndex(x => new { x.BranchId, x.ProductId, x.LotNo, x.ExpiryDate }).IsUnique().AreNullsDistinct(false);
        // US-003 "expiring soon" query.
        b.HasIndex(x => new { x.BranchId, x.ExpiryDate }).HasFilter("qty_on_hand > 0");

        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("stock_movements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(200);
        b.Property(x => x.RefType).HasMaxLength(20).IsRequired();
        b.HasIndex(x => x.StockLotId);
        b.HasOne<StockLot>().WithMany().HasForeignKey(x => x.StockLotId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
