using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockScribe.Api.Domain;
using StockScribe.Api.Features.Auth;
using StockScribe.Api.Infrastructure.Persistence;

namespace StockScribe.Api.Features.Receiving;

public sealed record ReceivablePoResponse(
    Guid Id, string Number, string Status, string Supplier, string SupplierCategory,
    DateTimeOffset? SentAt, DateTimeOffset? AutoCancelAt,
    int LineCount, int QtyOrdered, int QtyOutstanding, string UnitSummary, bool HasReceived);

public sealed record ReceivingLineResponse(
    Guid AllocationId, string ProductName, string Category, bool HasExpiry,
    string Unit, int UnitFactor, string BaseUnit,
    int QtyOrdered, int QtyReceived, int Outstanding);

public sealed record ReceivingResponse(
    Guid Id, string Number, string Status, string Supplier, string Branch,
    DateTimeOffset? SentAt, DateTimeOffset? AutoCancelAt, IReadOnlyList<ReceivingLineResponse> Lines);

public sealed record GoodsReceiptRequest(Guid PoId, Guid BranchId, List<GoodsReceiptLineRequest> Lines);
public sealed record GoodsReceiptLineRequest(Guid AllocationId, int Qty, string? LotNo, DateOnly? ExpiryDate);

public sealed record GoodsReceiptLineResponse(
    string Product, string Unit, int Qty, int QtyOrdered, int QtyReceivedTotal, int OutstandingAfter, string LotNo, DateOnly? ExpiryDate);

public sealed record GoodsReceiptResponse(
    Guid Id, string Number, DateTimeOffset ReceivedAt, string ReceivedBy, string Branch,
    GoodsReceiptPo Po, int TotalQty, int LotCount, IReadOnlyList<GoodsReceiptLineResponse> Lines);

public sealed record GoodsReceiptPo(Guid Id, string Number, string Status);

/// <summary>US-001 · receive goods against a PO on mobile (Slice 3, docs/sa/api-spec.md).</summary>
public static class ReceivingEndpoints
{
    /// <summary>Outstanding quantities are cancelled automatically this long after the PO was sent (US-001 AC 8).</summary>
    public static readonly TimeSpan OutstandingCancelAfter = TimeSpan.FromDays(7);

    private const string ProblemTypeBase = "https://stockscribe.dev/errors/";

    public static RouteGroupBuilder MapReceivingEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/branches/{branchId:guid}/receivable-pos", ListReceivable).WithTags("Receiving");
        api.MapGet("/purchase-orders/{id:guid}/receiving", GetReceiving).WithTags("Receiving");
        api.MapPost("/goods-receipts", Create).WithTags("Receiving");
        return api;
    }

    private static async Task<Results<Ok<List<ReceivablePoResponse>>, ProblemHttpResult>> ListReceivable(
        Guid branchId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (DenyBranch(principal.ToActor(), branchId) is { } denied) return denied;

        var orders = await LoadForBranch(db, branchId)
            .Where(p => p.Status == PurchaseOrderStatus.Sent || p.Status == PurchaseOrderStatus.PartiallyReceived)
            .OrderBy(p => p.SentAt)
            .ToListAsync(ct);

        var result = orders
            .Select(p => (Po: p, Mine: p.Lines.SelectMany(l => l.Allocations.Where(a => a.BranchId == branchId).Select(a => (Line: l, Allocation: a))).ToList()))
            .Where(x => x.Mine.Any(m => m.Allocation.Outstanding > 0))
            .Select(x => new ReceivablePoResponse(
                x.Po.Id,
                x.Po.Number,
                x.Po.Status.ToString(),
                x.Po.Supplier.Name,
                string.Join(" · ", x.Mine.Select(m => m.Line.Product.Category).Where(c => c.Length > 0).Distinct().Take(2)),
                x.Po.SentAt,
                x.Po.SentAt + OutstandingCancelAfter,
                x.Mine.Count,
                x.Mine.Sum(m => m.Allocation.QtyOrdered),
                x.Mine.Sum(m => m.Allocation.Outstanding),
                UnitSummary(x.Mine.Select(m => m.Line.UnitName)),
                x.Mine.Any(m => m.Allocation.QtyReceived > 0)))
            .ToList();

        return TypedResults.Ok(result);
    }

    private static async Task<Results<Ok<ReceivingResponse>, NotFound, ProblemHttpResult>> GetReceiving(
        Guid id, Guid branchId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (DenyBranch(principal.ToActor(), branchId) is { } denied) return denied;

        var po = await db.PurchaseOrders.AsNoTracking()
            .Include(p => p.Supplier)
            .Include(p => p.Lines).ThenInclude(l => l.Product)
            .Include(p => p.Lines).ThenInclude(l => l.Allocations)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == id, ct);
        if (po is null) return TypedResults.NotFound();

        var mine = po.Lines.OrderBy(l => l.LineNo).SelectMany(l => l.Allocations.Where(a => a.BranchId == branchId).Select(a => (Line: l, Allocation: a))).ToList();
        if (mine.Count == 0) return Problem(DomainException.Forbidden("forbidden", "ไม่มีสิทธิ์ · PO นี้ไม่ได้ส่งถึงสาขาของคุณ")); // AC 6

        var branch = await db.Branches.AsNoTracking().Where(b => b.Id == branchId).Select(b => b.Name).SingleAsync(ct);
        return TypedResults.Ok(new ReceivingResponse(
            po.Id, po.Number, po.Status.ToString(), po.Supplier.Name, branch, po.SentAt, po.SentAt + OutstandingCancelAfter,
            mine.Select(m => new ReceivingLineResponse(
                m.Allocation.Id, m.Line.Product.Name, m.Line.Product.Category, m.Line.Product.HasExpiry,
                m.Line.UnitName, m.Line.UnitFactor, m.Line.Product.BaseUnit,
                m.Allocation.QtyOrdered, m.Allocation.QtyReceived, m.Allocation.Outstanding)).ToList()));
    }

    private static async Task<Results<Created<GoodsReceiptResponse>, ProblemHttpResult>> Create(
        GoodsReceiptRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        ClaimsPrincipal principal,
        GoodsReceiptService service,
        AppDbContext db,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > GoodsReceipt.IdempotencyKeyMaxLength)
            return Problem(new DomainException("idempotency-key-required", "ต้องส่ง header Idempotency-Key (ไม่เกิน 64 ตัวอักษร)", 400));

        ReceiveResult result;
        try
        {
            result = await service.ReceiveAsync(
                request.PoId, request.BranchId, principal.ToActor(),
                request.Lines.Select(l => new ReceiveLineInput(l.AllocationId, l.Qty, l.LotNo, l.ExpiryDate)).ToList(),
                idempotencyKey, ct);
        }
        catch (DomainException ex)
        {
            return Problem(ex);
        }

        if (result.Receipt is null)
            // 422 (api-spec): `errors` keys like "lines[0].expiryDate" let the form highlight the field (AC 4, 5).
            return TypedResults.Problem(
                title: result.ErrorTitle,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypeBase + result.ErrorType,
                extensions: new Dictionary<string, object?> { ["errors"] = result.Errors });

        var response = await ToResponse(db, result.Receipt, ct);
        return TypedResults.Created($"/api/v1/goods-receipts/{response.Id}", response);
    }

    private static async Task<GoodsReceiptResponse> ToResponse(AppDbContext db, GoodsReceipt receipt, CancellationToken ct)
    {
        var allocationIds = receipt.Lines.Select(l => l.AllocationId).ToList();
        var units = await db.PurchaseOrders.AsNoTracking()
            .Where(p => p.Id == receipt.PurchaseOrderId)
            .SelectMany(p => p.Lines)
            .SelectMany(l => l.Allocations.Where(a => allocationIds.Contains(a.Id)).Select(a => new { a.Id, l.UnitName }))
            .ToDictionaryAsync(x => x.Id, x => x.UnitName, ct);

        return new GoodsReceiptResponse(
            receipt.Id, receipt.Number, receipt.ReceivedAt, receipt.ReceivedBy.DisplayName, receipt.Branch.Name,
            new GoodsReceiptPo(receipt.PurchaseOrder.Id, receipt.PurchaseOrder.Number, receipt.PurchaseOrder.Status.ToString()),
            receipt.Lines.Sum(l => l.Qty),
            receipt.Lines.Select(l => l.StockLotId).Distinct().Count(),
            receipt.Lines.Select(l => new GoodsReceiptLineResponse(
                l.StockLot.Product.Name, units[l.AllocationId], l.Qty,
                l.Allocation.QtyOrdered, l.Allocation.QtyReceived, l.Allocation.Outstanding, l.LotNo, l.ExpiryDate)).ToList());
    }

    private static IQueryable<PurchaseOrder> LoadForBranch(AppDbContext db, Guid branchId) => db.PurchaseOrders.AsNoTracking()
        .Include(p => p.Supplier)
        .Include(p => p.Lines).ThenInclude(l => l.Product)
        .Include(p => p.Lines).ThenInclude(l => l.Allocations)
        .AsSplitQuery()
        .Where(p => p.Lines.Any(l => l.Allocations.Any(a => a.BranchId == branchId)));

    /// <summary>rbac.md: receiving is for Staff / BranchManager of that branch only.</summary>
    private static ProblemHttpResult? DenyBranch(Actor actor, Guid branchId) =>
        actor.Role is UserRole.Staff or UserRole.BranchManager && actor.BranchId == branchId
            ? null
            : Problem(DomainException.Forbidden("forbidden", "ไม่มีสิทธิ์ดูรายการรับของของสาขานี้"));

    private static string UnitSummary(IEnumerable<string> units) => string.Join(", ", units.Distinct());

    private static ProblemHttpResult Problem(DomainException ex) =>
        TypedResults.Problem(title: ex.Title, statusCode: ex.StatusCode, type: ProblemTypeBase + ex.Type);
}
