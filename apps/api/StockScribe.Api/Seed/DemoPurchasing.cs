namespace StockScribe.Api.Seed;

public sealed record DemoSupplier(string Name, decimal MinOrderAmount);

/// <param name="PurchaseUnit">Unit POs use, e.g. "ลัง"; <paramref name="Factor"/> base units each.</param>
public sealed record DemoProduct(string Sku, string Name, string Category, string BaseUnit, string PurchaseUnit, int Factor, bool HasExpiry);

public sealed record DemoLine(string Sku, int Qty, decimal UnitPrice, int QtyAlreadyReceived = 0);

/// <param name="SentHoursAgo">Null = still waiting for approval; otherwise sent to the supplier that long ago.</param>
public sealed record DemoPurchaseOrder(string Number, string Supplier, string DeliverToBranchCode, DemoLine[] Lines, double? SentHoursAgo = null);

/// <summary>Suppliers, products and demo POs from docs/sa/seed-data.md (fictional data).</summary>
public static class DemoPurchasing
{
    public const string SiamFarm = "บจก. สยามฟาร์มเฟรช";
    public const string Thanthip = "บจก. ธารทิพย์ เบฟเวอเรจ";
    public const string RungRueang = "บจก. รุ่งเรืองฟู้ดส์";

    public static readonly DemoSupplier[] Suppliers =
    [
        new(SiamFarm, 3000m),
        new(Thanthip, 3000m),
        new(RungRueang, 3000m),
    ];

    public static readonly DemoProduct[] Products =
    [
        new("MILK-UHT-1L", "นมสด UHT รสจืด 1 ลิตร", "นม & ผลิตภัณฑ์นม", "กล่อง", "ลัง", 12, true),
        new("BREAD-400", "ขนมปังแซนด์วิช 400 กรัม", "เบเกอรี่", "ห่อ", "ห่อ", 1, true),
        new("YOGURT-135", "โยเกิร์ตรสธรรมชาติ 135 กรัม", "นม & ผลิตภัณฑ์นม", "ถ้วย", "แพ็ค", 4, true),
        new("WATER-600", "น้ำดื่ม 600 มล.", "เครื่องดื่ม", "ขวด", "แพ็ค 12", 12, false),
        new("WATER-1500", "น้ำดื่ม 1.5 ลิตร", "เครื่องดื่ม", "ขวด", "แพ็ค 6", 6, false),
        new("GREENTEA-500", "ชาเขียวพร้อมดื่ม 500 มล.", "เครื่องดื่ม", "ขวด", "แพ็ค 12", 12, true),
        new("NOODLE-TOMYUM", "บะหมี่กึ่งสำเร็จรูป รสต้มยำ", "อาหารแห้ง", "ซอง", "ลัง", 30, true),
        new("SARDINE-CAN", "ปลากระป๋องในซอสมะเขือเทศ", "อาหารแห้ง", "กระป๋อง", "ลัง", 48, true),
        new("OYSTER-300", "ซอสหอยนางรม 300 มล.", "เครื่องปรุง", "ขวด", "ลัง", 24, true),
        new("VINEGAR-700", "น้ำส้มสายชู 700 มล.", "เครื่องปรุง", "ขวด", "ลัง", 12, false),
    ];

    public static DemoProduct Product(string sku) => Products.Single(p => p.Sku == sku);

    /// <summary>W02 approval queue, all to สาขา 2. Subtotals: 4,200 · 1,560 · 2,880 (manager) and 8,500 (owner).</summary>
    public static readonly DemoPurchaseOrder[] PendingApproval =
    [
        new("PO-2026-0835", Thanthip, "B2", [new("WATER-600", 12, 60m), new("GREENTEA-500", 12, 250m), new("WATER-1500", 2, 240m)]),
        new("PO-2026-0836", SiamFarm, "B2", [new("MILK-UHT-1L", 2, 420m), new("BREAD-400", 24, 30m)]),
        new("PO-2026-0837", RungRueang, "B2", [new("NOODLE-TOMYUM", 8, 180m), new("SARDINE-CAN", 2, 720m)]),
        new("PO-2026-0838", SiamFarm, "B2", [new("MILK-UHT-1L", 15, 420m), new("YOGURT-135", 10, 52m), new("BREAD-400", 56, 30m)]),
    ];

    /// <summary>
    /// M02 receiving list for สาขา 2 (US-001). 0842: milk 10 ลัง, 6 received (M02-B). 0808: 20 h 14 min before the
    /// 7-day cut-off. 0815: sent, 2 days 14 h left.
    /// </summary>
    public static readonly DemoPurchaseOrder[] Receiving =
    [
        new("PO-2026-0842", SiamFarm, "B2",
            [new("MILK-UHT-1L", 10, 420m, QtyAlreadyReceived: 6), new("YOGURT-135", 6, 52m), new("BREAD-400", 20, 30m)],
            SentHoursAgo: 48),
        new("PO-2026-0808", SiamFarm, "B2", [new("MILK-UHT-1L", 8, 420m, QtyAlreadyReceived: 4)], SentHoursAgo: 7 * 24 - 20.23),
        new("PO-2026-0815", Thanthip, "B2", [new("WATER-600", 7, 60m)], SentHoursAgo: 7 * 24 - 62),
    ];

    public static IEnumerable<DemoPurchaseOrder> All => PendingApproval.Concat(Receiving);
}
