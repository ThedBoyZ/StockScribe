using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using Npgsql;
using StockScribe.Api.Common;
using StockScribe.Api.Domain;
using StockScribe.Api.Infrastructure.Mongo;
using StockScribe.Api.Infrastructure.Persistence;

namespace StockScribe.Api.Features.Receiving;

public sealed record ReceiveLineInput(Guid AllocationId, int Qty, string? LotNo, DateOnly? ExpiryDate);

/// <summary>Either the receipt (new or replayed by idempotency key) or a 422 with per-field errors.</summary>
public sealed record ReceiveResult(GoodsReceipt? Receipt, bool Replayed, string? ErrorTitle, string? ErrorType, Dictionary<string, string[]>? Errors)
{
    public static ReceiveResult Ok(GoodsReceipt receipt, bool replayed) => new(receipt, replayed, null, null, null);
    public static ReceiveResult Invalid(string title, string type, Dictionary<string, string[]> errors) => new(null, false, title, type, errors);
}

/// <summary>
/// US-001: records a goods receipt in one transaction — GRN + lines, allocation qty_received,
/// stock lots (+ ledger movements), PO status — then writes the audit log.
/// Permission and state problems throw <see cref="DomainException"/> (403 / 409).
/// </summary>
public sealed class GoodsReceiptService(AppDbContext db, AuditLog audit, TimeProvider time)
{
    public async Task<ReceiveResult> ReceiveAsync(
        Guid poId, Guid branchId, Actor actor, IReadOnlyList<ReceiveLineInput> lines, string idempotencyKey, CancellationToken ct = default)
    {
        if (actor.Role is not (UserRole.Staff or UserRole.BranchManager) || actor.BranchId != branchId)
            throw DomainException.Forbidden("forbidden", "ไม่มีสิทธิ์รับของของสาขานี้");

        // AC 9: the same form submitted twice returns the first receipt.
        if (await FindByKeyAsync(idempotencyKey, ct) is { } existing)
            return ReceiveResult.Ok(existing, replayed: true);

        var po = await db.PurchaseOrders
            .Include(p => p.Lines).ThenInclude(l => l.Product)
            .Include(p => p.Lines).ThenInclude(l => l.Allocations)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == poId, ct)
            ?? throw new DomainException("not-found", "ไม่พบ PO นี้", 404);

        if (po.Allocations.All(a => a.BranchId != branchId))
            throw DomainException.Forbidden("forbidden", "PO นี้ไม่ได้ส่งถึงสาขาของคุณ"); // AC 6

        var today = time.TodayInBangkok();
        var errors = new Dictionary<string, string[]>();
        string? title = null;
        var type = "validation-failed";
        var accepted = new List<(ReceiveLineInput Input, PurchaseOrderLine Line, PurchaseOrderAllocation Allocation, string LotNo)>();

        for (var i = 0; i < lines.Count; i++)
        {
            var input = lines[i];
            var line = po.Lines.SingleOrDefault(l => l.Allocations.Any(a => a.Id == input.AllocationId));
            var allocation = line?.Allocations.Single(a => a.Id == input.AllocationId);
            if (line is null || allocation is null)
            {
                errors[$"lines[{i}].allocationId"] = ["ไม่พบรายการนี้ใน PO"];
                continue;
            }
            if (allocation.BranchId != branchId)
                throw DomainException.Forbidden("forbidden", "ไม่มีสิทธิ์รับของของสาขาอื่น");
            if (input.Qty == 0) continue; // not delivered this round
            if (input.Qty < 0)
            {
                errors[$"lines[{i}].qty"] = ["จำนวนต้องไม่ติดลบ"];
                continue;
            }
            if (input.Qty > allocation.Outstanding)
            {
                var message = $"รับได้ไม่เกิน {allocation.Outstanding}"; // AC 4
                errors[$"lines[{i}].qty"] = [message];
                title ??= message;
                type = "over-receive";
            }

            var lotNo = input.LotNo?.Trim();
            if (line.Product.HasExpiry)
            {
                if (input.ExpiryDate is null)
                    errors[$"lines[{i}].expiryDate"] = ["กรุณาระบุวันหมดอายุ"]; // AC 5
                else if (input.ExpiryDate < today)
                    errors[$"lines[{i}].expiryDate"] = ["วันหมดอายุต้องไม่ก่อนวันนี้"];
                if (string.IsNullOrEmpty(lotNo))
                    errors[$"lines[{i}].lotNo"] = ["กรุณาระบุเลขล็อต"];
            }
            if (lotNo is { Length: > StockLot.LotNoMaxLength })
                errors[$"lines[{i}].lotNo"] = [$"เลขล็อตยาวได้ไม่เกิน {StockLot.LotNoMaxLength} ตัวอักษร"];

            accepted.Add((input, line, allocation, string.IsNullOrEmpty(lotNo) ? "NO-LOT" : lotNo));
        }

        if (errors.Count == 0 && accepted.Count == 0)
            errors["lines"] = ["กรอกจำนวนที่รับอย่างน้อย 1 รายการ"];
        if (errors.Count > 0)
            return ReceiveResult.Invalid(title ?? "ข้อมูลรับของไม่ครบหรือไม่ถูกต้อง", type, errors);

        var now = time.GetUtcNow();
        po.Receive(branchId, accepted.Select(a => (a.Allocation.Id, a.Input.Qty)).ToList(), now);

        var receipt = new GoodsReceipt(await NextNumberAsync(ct), po.Id, branchId, actor.UserId, now, idempotencyKey);
        foreach (var (input, line, allocation, lotNo) in accepted)
        {
            var expiry = line.Product.HasExpiry ? input.ExpiryDate : null;
            var lot = await db.StockLots.SingleOrDefaultAsync(
                    l => l.BranchId == branchId && l.ProductId == line.ProductId && l.LotNo == lotNo && l.ExpiryDate == expiry, ct)
                ?? db.StockLots.Local.SingleOrDefault(
                    l => l.BranchId == branchId && l.ProductId == line.ProductId && l.LotNo == lotNo && l.ExpiryDate == expiry);
            if (lot is null)
            {
                lot = new StockLot(branchId, line.ProductId, lotNo, expiry, Math.Round(line.UnitPrice / line.UnitFactor, 4), now);
                db.StockLots.Add(lot);
            }

            var baseQty = input.Qty * line.UnitFactor;
            db.StockMovements.Add(lot.Receive(baseQty, receipt.Id, actor.UserId, now));
            receipt.AddLine(allocation.Id, input.Qty, baseQty, lotNo, expiry, lot);
        }
        db.GoodsReceipts.Add(receipt);

        try
        {
            await db.SaveChangesAsync(ct); // one transaction
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
                                            && pg.ConstraintName == "ix_goods_receipts_idempotency_key")
        {
            // A parallel retry with the same key won the race: return its receipt.
            db.ChangeTracker.Clear();
            return ReceiveResult.Ok((await FindByKeyAsync(idempotencyKey, ct))!, replayed: true);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation })
        {
            throw new DomainException("concurrency-conflict", "มีการรับของ PO นี้พร้อมกัน โหลดข้อมูลใหม่แล้วลองอีกครั้ง", 409);
        }

        await audit.WriteAsync(new AuditEntry
        {
            At = now.UtcDateTime,
            Action = "GoodsReceipt.Created",
            EntityType = nameof(GoodsReceipt),
            EntityId = receipt.Id,
            EntityNumber = receipt.Number,
            UserId = actor.UserId,
            UserName = actor.Name,
            UserRole = actor.Role.ToString(),
            Data = new BsonDocument
            {
                { "po", po.Number },
                { "poStatus", po.Status.ToString() },
                { "lines", receipt.Lines.Count },
            },
        }, ct);

        return ReceiveResult.Ok((await FindByKeyAsync(idempotencyKey, ct))!, replayed: false);
    }

    public Task<GoodsReceipt?> FindByKeyAsync(string key, CancellationToken ct) => db.GoodsReceipts.AsNoTracking()
        .Include(r => r.PurchaseOrder)
        .Include(r => r.Branch)
        .Include(r => r.ReceivedBy)
        .Include(r => r.Lines).ThenInclude(l => l.Allocation)
        .Include(r => r.Lines).ThenInclude(l => l.StockLot).ThenInclude(s => s.Product)
        .AsSplitQuery()
        .SingleOrDefaultAsync(r => r.IdempotencyKey == key, ct);

    private async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var next = await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{AppDbContext.GoodsReceiptNumberSequence}') AS \"Value\"")
            .SingleAsync(ct);
        return $"GRN-{time.NowInBangkok().Year}-{next:0000}";
    }
}
