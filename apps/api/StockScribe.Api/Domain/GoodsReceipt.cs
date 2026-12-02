namespace StockScribe.Api.Domain;

/// <summary>ใบรับของ (GRN): one delivery received by one branch against one PO (US-001).</summary>
public sealed class GoodsReceipt
{
    public const int NumberMaxLength = 20;
    public const int IdempotencyKeyMaxLength = 64;

    private readonly List<GoodsReceiptLine> _lines = [];

    public Guid Id { get; private set; }
    public string Number { get; private set; } = null!;
    public Guid PurchaseOrderId { get; private set; }
    public PurchaseOrder PurchaseOrder { get; private set; } = null!;
    public Guid BranchId { get; private set; }
    public Branch Branch { get; private set; } = null!;
    public Guid ReceivedById { get; private set; }
    public User ReceivedBy { get; private set; } = null!;
    public DateTimeOffset ReceivedAt { get; private set; }
    /// <summary>Client-generated per form; a retry with the same key returns this receipt (US-001 AC 9).</summary>
    public string IdempotencyKey { get; private set; } = null!;

    public IReadOnlyList<GoodsReceiptLine> Lines => _lines;

    private GoodsReceipt() { } // EF Core

    public GoodsReceipt(string number, Guid purchaseOrderId, Guid branchId, Guid receivedById, DateTimeOffset receivedAt, string idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(idempotencyKey.Length, IdempotencyKeyMaxLength, nameof(idempotencyKey));

        Id = Guid.CreateVersion7();
        Number = number;
        PurchaseOrderId = purchaseOrderId;
        BranchId = branchId;
        ReceivedById = receivedById;
        ReceivedAt = receivedAt;
        IdempotencyKey = idempotencyKey;
    }

    public void AddLine(Guid allocationId, int qty, int baseQty, string lotNo, DateOnly? expiryDate, StockLot lot) =>
        _lines.Add(new GoodsReceiptLine(Id, allocationId, qty, baseQty, lotNo, expiryDate, lot));
}

public sealed class GoodsReceiptLine
{
    public Guid Id { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid AllocationId { get; private set; }
    public PurchaseOrderAllocation Allocation { get; private set; } = null!;
    /// <summary>Purchase units (e.g. ลัง).</summary>
    public int Qty { get; private set; }
    /// <summary>Qty × unit factor (e.g. กล่อง).</summary>
    public int BaseQty { get; private set; }
    public string LotNo { get; private set; } = null!;
    public DateOnly? ExpiryDate { get; private set; }
    public Guid StockLotId { get; private set; }
    public StockLot StockLot { get; private set; } = null!;

    private GoodsReceiptLine() { } // EF Core

    internal GoodsReceiptLine(Guid receiptId, Guid allocationId, int qty, int baseQty, string lotNo, DateOnly? expiryDate, StockLot lot)
    {
        Id = Guid.CreateVersion7();
        GoodsReceiptId = receiptId;
        AllocationId = allocationId;
        Qty = qty;
        BaseQty = baseQty;
        LotNo = lotNo;
        ExpiryDate = expiryDate;
        StockLot = lot;
        StockLotId = lot.Id;
    }
}

/// <summary>Stock of one product lot in one branch, in base units. Same lot received again adds to this row.</summary>
public sealed class StockLot
{
    public const int LotNoMaxLength = 40;

    public Guid Id { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ProductId { get; private set; }
    public Product Product { get; private set; } = null!;
    public string LotNo { get; private set; } = null!;
    public DateOnly? ExpiryDate { get; private set; }
    public int QtyOnHand { get; private set; }
    /// <summary>Cost per base unit when received (numeric(12,4)); values expiring stock (US-003).</summary>
    public decimal UnitCost { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public uint Version { get; private set; }

    private StockLot() { } // EF Core

    public StockLot(Guid branchId, Guid productId, string lotNo, DateOnly? expiryDate, decimal unitCost, DateTimeOffset receivedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lotNo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lotNo.Length, LotNoMaxLength, nameof(lotNo));

        Id = Guid.CreateVersion7();
        BranchId = branchId;
        ProductId = productId;
        LotNo = lotNo;
        ExpiryDate = expiryDate;
        UnitCost = unitCost;
        ReceivedAt = receivedAt;
    }

    /// <summary>Adds received base units and returns the ledger entry (stock_movements is append-only).</summary>
    public StockMovement Receive(int baseQty, Guid receiptId, Guid userId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseQty);
        QtyOnHand += baseQty;
        return new StockMovement(Id, baseQty, StockMovementType.Receive, null, "GoodsReceipt", receiptId, userId, now);
    }
}

public enum StockMovementType
{
    Receive,
    AdjustWaste,
    AdjustCount,
}

/// <summary>
/// Append-only stock ledger. Invariant (checked by an integration test):
/// stock_lots.qty_on_hand = Σ qty_change of that lot.
/// </summary>
public sealed class StockMovement
{
    public Guid Id { get; private set; }
    public Guid StockLotId { get; private set; }
    public int QtyChange { get; private set; }
    public StockMovementType Type { get; private set; }
    public string? Reason { get; private set; }
    public string RefType { get; private set; } = null!;
    public Guid RefId { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private StockMovement() { } // EF Core

    internal StockMovement(Guid stockLotId, int qtyChange, StockMovementType type, string? reason, string refType, Guid refId, Guid createdById, DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7();
        StockLotId = stockLotId;
        QtyChange = qtyChange;
        Type = type;
        Reason = reason;
        RefType = refType;
        RefId = refId;
        CreatedById = createdById;
        CreatedAt = createdAt;
    }
}
