using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StockScribe.Api.Common;
using StockScribe.Api.Domain;
using StockScribe.Api.Features.Auth;
using StockScribe.Api.Features.Receiving;
using StockScribe.Api.Infrastructure.Persistence;

namespace StockScribe.Api.Seed;

/// <summary>
/// Inserts the demo data that is missing (docs/sa/seed-data.md). Safe to run on every start:
/// branches match on code, personas on persona_key, suppliers on name, products on SKU, POs on number.
/// </summary>
public sealed class DemoSeeder(AppDbContext db, GoodsReceiptService receiving, TimeProvider time, ILogger<DemoSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var branches = await SeedBranchesAsync(ct);
        await SeedPersonasAsync(branches, ct);
        var suppliers = await SeedSuppliersAsync(ct);
        var products = await SeedProductsAsync(ct);
        var added = await db.SaveChangesAsync(ct); // personas must exist before POs are approved in their name

        var created = await SeedPurchaseOrdersAsync(branches, suppliers, products, ct);
        added += await db.SaveChangesAsync(ct);
        await ReceiveEarlierDeliveriesAsync(created, branches, ct);
        logger.LogInformation("Demo seed finished, {Added} rows added", added);
    }

    /// <summary>
    /// "รีเซ็ตข้อมูลเดโม": deletes demo POs with their receipts, and the stock of the demo branches, then seeds again
    /// so the next visitor starts from the same state.
    /// </summary>
    public async Task ResetPurchaseOrdersAsync(CancellationToken ct = default)
    {
        var numbers = DemoPurchasing.All.Select(p => p.Number).ToList();
        var codes = DemoPersonas.Branches.Select(b => b.Code).ToList();
        var branchIds = await db.Branches.Where(b => codes.Contains(b.Code)).Select(b => b.Id).ToListAsync(ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.GoodsReceipts.Where(r => numbers.Contains(r.PurchaseOrder.Number)).ExecuteDeleteAsync(ct); // gr_lines cascade
        await db.StockMovements.Where(m => db.StockLots.Any(l => l.Id == m.StockLotId && branchIds.Contains(l.BranchId))).ExecuteDeleteAsync(ct);
        await db.StockLots.Where(l => branchIds.Contains(l.BranchId)).ExecuteDeleteAsync(ct);
        await db.PurchaseOrders.Where(p => numbers.Contains(p.Number)).ExecuteDeleteAsync(ct); // lines, allocations cascade
        await tx.CommitAsync(ct);

        await SeedAsync(ct);
    }

    private async Task<Dictionary<string, Branch>> SeedBranchesAsync(CancellationToken ct)
    {
        var codes = DemoPersonas.Branches.Select(b => b.Code).ToList();
        var branches = await db.Branches.Where(b => codes.Contains(b.Code)).ToDictionaryAsync(b => b.Code, ct);
        foreach (var (code, name) in DemoPersonas.Branches.Where(b => !branches.ContainsKey(b.Code)))
            db.Branches.Add(branches[code] = new Branch(code, name));
        return branches;
    }

    private async Task SeedPersonasAsync(Dictionary<string, Branch> branches, CancellationToken ct)
    {
        var existing = await db.Users.Where(u => u.PersonaKey != null).Select(u => u.PersonaKey!).ToListAsync(ct);
        foreach (var p in DemoPersonas.All.Where(p => !existing.Contains(p.Key)))
        {
            var branchId = p.BranchCode is null ? (Guid?)null : branches[p.BranchCode].Id;
            db.Users.Add(User.CreatePersona(p.Key, p.Name, p.Role, branchId));
        }
    }

    private async Task<Dictionary<string, Supplier>> SeedSuppliersAsync(CancellationToken ct)
    {
        var names = DemoPurchasing.Suppliers.Select(s => s.Name).ToList();
        var suppliers = await db.Suppliers.Where(s => names.Contains(s.Name)).ToDictionaryAsync(s => s.Name, ct);
        foreach (var s in DemoPurchasing.Suppliers.Where(s => !suppliers.ContainsKey(s.Name)))
            db.Suppliers.Add(suppliers[s.Name] = new Supplier(s.Name, s.MinOrderAmount));
        return suppliers;
    }

    private async Task<Dictionary<string, Product>> SeedProductsAsync(CancellationToken ct)
    {
        var skus = DemoPurchasing.Products.Select(p => p.Sku).ToList();
        var products = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku, ct);
        foreach (var p in DemoPurchasing.Products)
        {
            if (products.TryGetValue(p.Sku, out var existing))
                existing.UpdateDetails(p.Name, p.Category, p.BaseUnit, p.HasExpiry); // rows from older seeds lack these
            else
                db.Products.Add(products[p.Sku] = new Product(p.Sku, p.Name, p.Category, p.BaseUnit, p.HasExpiry));
        }
        return products;
    }

    private async Task<List<(DemoPurchaseOrder Demo, PurchaseOrder Po)>> SeedPurchaseOrdersAsync(
        Dictionary<string, Branch> branches,
        Dictionary<string, Supplier> suppliers,
        Dictionary<string, Product> products,
        CancellationToken ct)
    {
        var numbers = DemoPurchasing.All.Select(p => p.Number).ToList();
        var existing = await db.PurchaseOrders.Where(p => numbers.Contains(p.Number)).Select(p => p.Number).ToListAsync(ct);
        var owner = await db.Users.SingleAsync(u => u.PersonaKey == "owner", ct);
        var ownerActor = new Actor(owner.Id, owner.DisplayName, owner.Role, owner.BranchId);
        var now = time.GetUtcNow();
        var created = new List<(DemoPurchaseOrder, PurchaseOrder)>();

        foreach (var (demo, i) in DemoPurchasing.All.Select((d, i) => (d, i)).Where(x => !existing.Contains(x.d.Number)))
        {
            var branchId = branches[demo.DeliverToBranchCode].Id;
            var po = new PurchaseOrder(demo.Number, suppliers[demo.Supplier].Id);
            foreach (var line in demo.Lines)
            {
                var product = DemoPurchasing.Product(line.Sku);
                po.AddLine(products[line.Sku].Id, product.PurchaseUnit, line.Qty, line.UnitPrice, product.Factor, branchId);
            }

            if (demo.SentHoursAgo is { } hours)
            {
                var sentAt = now.AddHours(-hours);
                po.Submit(branchId, sentAt.AddHours(-3));
                po.Approve(ownerActor, sentAt.AddHours(-1));
                po.MarkSent(sentAt);
            }
            else
            {
                // Submitted a few hours ago, oldest first, so the queue looks like a normal morning.
                po.Submit(branchId, now.AddHours(-(DemoPurchasing.PendingApproval.Length - i) * 2));
            }
            db.PurchaseOrders.Add(po);
            created.Add((demo, po));
        }
        return created;
    }

    /// <summary>Records the first deliveries of the receiving demo POs through the real receiving flow.</summary>
    private async Task ReceiveEarlierDeliveriesAsync(
        List<(DemoPurchaseOrder Demo, PurchaseOrder Po)> created, Dictionary<string, Branch> branches, CancellationToken ct)
    {
        var staff = await db.Users.SingleAsync(u => u.PersonaKey == "staff-b2", ct);
        var actor = new Actor(staff.Id, staff.DisplayName, staff.Role, staff.BranchId);
        var today = time.TodayInBangkok();

        foreach (var (demo, po) in created.Where(c => c.Demo.Lines.Any(l => l.QtyAlreadyReceived > 0)))
        {
            var branchId = branches[demo.DeliverToBranchCode].Id;
            var lines = demo.Lines
                .Select((l, i) => (Demo: l, Line: po.Lines[i]))
                .Where(x => x.Demo.QtyAlreadyReceived > 0)
                .Select(x => new ReceiveLineInput(
                    x.Line.Allocations.Single(a => a.BranchId == branchId).Id,
                    x.Demo.QtyAlreadyReceived,
                    $"L{today:yyMM}-A",
                    today.AddDays(9)))
                .ToList();

            var result = await receiving.ReceiveAsync(po.Id, branchId, actor, lines, $"demo-seed-{demo.Number}", ct);
            if (result.Receipt is null)
                throw new InvalidOperationException($"Demo receipt for {demo.Number} failed: {result.ErrorTitle}");
        }
    }
}

/// <summary>Runs <see cref="DemoSeeder"/> at start-up when SEED_DEMO=true (migrations must already be applied).</summary>
internal sealed class DemoSeedHostedService(IServiceScopeFactory scopes, IOptions<DemoOptions> demo) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        if (!demo.Value.Seed) return;
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedAsync(ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
