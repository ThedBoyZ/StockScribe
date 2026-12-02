using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockScribe.Api.Infrastructure.Persistence;
using StockScribe.Api.Seed;

namespace StockScribe.Tests.Integration;

/// <summary>US-001 through HTTP: partial receipts, over-receive, expiry, idempotency, branch permissions, stock ledger.</summary>
[Collection(IntegrationCollection.Name)]
[Trait("Category", "Integration")]
public class ReceivingEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = db.CreateFactory(settings: new Dictionary<string, string?> { ["DEMO_MODE"] = "true", ["SEED_DEMO"] = "true" });
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoSeeder>().ResetPurchaseOrdersAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Staff_sees_the_branch_2_pos_waiting_for_delivery()
    {
        var (client, branchId) = await LoginAs("staff-b2");

        var list = await Json(await client.GetAsync($"/api/v1/branches/{branchId}/receivable-pos"));

        Assert.Equal(["PO-2026-0808", "PO-2026-0815", "PO-2026-0842"], list.EnumerateArray().Select(p => p.GetProperty("number").GetString()).Order());
        var po0842 = list.EnumerateArray().Single(p => p.GetProperty("number").GetString() == "PO-2026-0842");
        Assert.Equal("PartiallyReceived", po0842.GetProperty("status").GetString());
        Assert.Equal(4 + 6 + 20, po0842.GetProperty("qtyOutstanding").GetInt32());
    }

    [Fact]
    public async Task Partial_then_full_receipt_closes_the_po_with_two_receipts_and_updates_stock()
    {
        var (client, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(client, "PO-2026-0808", branchId); // milk: ordered 8, received 4
        var milk = po.GetProperty("lines")[0];
        Assert.Equal(4, milk.GetProperty("outstanding").GetInt32());

        var first = await Receive(client, po, branchId, [(milk, 3, "L-TEST-1", Today(10))]);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstBody = await Json(first);
        Assert.Equal("PartiallyReceived", firstBody.GetProperty("po").GetProperty("status").GetString()); // AC 2
        Assert.Equal(1, firstBody.GetProperty("lines")[0].GetProperty("outstandingAfter").GetInt32());

        var second = await Json(await Receive(client, po, branchId, [(milk, 1, "L-TEST-1", Today(10))]));
        Assert.Equal("Closed", second.GetProperty("po").GetProperty("status").GetString()); // AC 1, 3

        await using var scope = _factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(3, await context.GoodsReceipts.CountAsync(r => r.PurchaseOrder.Number == "PO-2026-0808")); // seed + 2
        var lot = await context.StockLots.SingleAsync(l => l.BranchId == branchId && l.LotNo == "L-TEST-1");
        Assert.Equal(4 * 12, lot.QtyOnHand); // 4 ลัง × 12 กล่อง, same lot added up
    }

    [Fact]
    public async Task Over_receive_is_422_with_the_limit_in_the_message()
    {
        var (client, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(client, "PO-2026-0842", branchId);
        var milk = po.GetProperty("lines")[0]; // outstanding 4

        var response = await Receive(client, po, branchId, [(milk, 6, "L1", Today(5))]);
        var body = await Json(response);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode); // AC 4
        Assert.Equal("รับได้ไม่เกิน 4", body.GetProperty("title").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty("lines[0].qty", out _));
    }

    [Fact]
    public async Task Expiry_date_is_required_for_products_that_expire()
    {
        var (client, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(client, "PO-2026-0842", branchId);

        var response = await Receive(client, po, branchId, [(po.GetProperty("lines")[1], 2, "Y1", null)]);
        var body = await Json(response);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode); // AC 5
        Assert.True(body.GetProperty("errors").TryGetProperty("lines[0].expiryDate", out _));
    }

    [Fact]
    public async Task Retrying_with_the_same_idempotency_key_returns_the_same_receipt()
    {
        var (client, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(client, "PO-2026-0815", branchId); // water, no expiry
        var water = po.GetProperty("lines")[0];
        var key = Guid.NewGuid().ToString();

        var first = await Json(await Receive(client, po, branchId, [(water, 2, null, null)], key));
        var retry = await Receive(client, po, branchId, [(water, 2, null, null)], key);

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode); // AC 9
        Assert.Equal(first.GetProperty("number").GetString(), (await Json(retry)).GetProperty("number").GetString());
        var after = await Receiving(client, "PO-2026-0815", branchId);
        Assert.Equal(5, after.GetProperty("lines")[0].GetProperty("outstanding").GetInt32()); // received once, not twice
    }

    [Fact]
    public async Task Other_roles_and_branches_get_403()
    {
        var (staff, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(staff, "PO-2026-0842", branchId);
        var otherBranch = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/v1/branches/{otherBranch}/receivable-pos")).StatusCode); // AC 6
        Assert.Equal(HttpStatusCode.Forbidden, (await Receive(staff, po, otherBranch, [(po.GetProperty("lines")[0], 1, "L", Today(3))])).StatusCode);

        var (purchasing, _) = await LoginAs("purchasing");
        Assert.Equal(HttpStatusCode.Forbidden, (await purchasing.GetAsync($"/api/v1/branches/{branchId}/receivable-pos")).StatusCode);
    }

    [Fact]
    public async Task Stock_on_hand_always_equals_the_sum_of_the_ledger()
    {
        var (client, branchId) = await LoginAs("staff-b2");
        var po = await Receiving(client, "PO-2026-0842", branchId);
        var lines = po.GetProperty("lines");
        await Receive(client, po, branchId, [(lines[0], 4, "L-A", Today(9)), (lines[1], 6, "Y-A", Today(20)), (lines[2], 10, "B-A", Today(3))]);

        await using var scope = _factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mismatched = await context.StockLots
            .Where(l => l.QtyOnHand != context.StockMovements.Where(m => m.StockLotId == l.Id).Sum(m => m.QtyChange))
            .CountAsync();
        Assert.Equal(0, mismatched);
    }

    private static DateOnly Today(int plusDays) => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(plusDays);

    private async Task<(HttpClient Client, Guid BranchId)> LoginAs(string personaKey)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var personas = await Json(await client.GetAsync("/api/v1/auth/personas"));
        var id = personas.EnumerateArray().Single(p => p.GetProperty("key").GetString() == personaKey).GetProperty("id").GetGuid();
        var me = await Json(await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { personaId = id }));
        var branch = me.GetProperty("branch");
        var branchId = branch.ValueKind == JsonValueKind.Null
            ? await BranchId("B2")
            : branch.GetProperty("id").GetGuid();
        return (client, branchId);
    }

    private async Task<Guid> BranchId(string code)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Branches.Where(b => b.Code == code).Select(b => b.Id).SingleAsync();
    }

    private async Task<JsonElement> Receiving(HttpClient client, string number, Guid branchId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var poId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().PurchaseOrders.Where(p => p.Number == number).Select(p => p.Id).SingleAsync();
        var response = await client.GetAsync($"/api/v1/purchase-orders/{poId}/receiving?branchId={branchId}");
        response.EnsureSuccessStatusCode();
        return await Json(response);
    }

    private static Task<HttpResponseMessage> Receive(
        HttpClient client, JsonElement po, Guid branchId,
        (JsonElement Line, int Qty, string? LotNo, DateOnly? Expiry)[] lines, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/goods-receipts")
        {
            Content = JsonContent.Create(new
            {
                poId = po.GetProperty("id").GetGuid(),
                branchId,
                lines = lines.Select(l => new { allocationId = l.Line.GetProperty("allocationId").GetGuid(), qty = l.Qty, lotNo = l.LotNo, expiryDate = l.Expiry }),
            }),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
