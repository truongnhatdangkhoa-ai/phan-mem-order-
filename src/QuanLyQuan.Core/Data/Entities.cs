namespace QuanLyQuan.Data;

public static class Perm
{
    public const int Order = 1;          // gọi món, nhận order điện thoại
    public const int Pay = 2;            // thanh toán, in hoá đơn
    public const int CancelSent = 4;     // giảm giá, huỷ món đã gửi bếp
    public const int EditMenu = 8;       // sửa thực đơn, giá
    public const int ViewReports = 16;   // xem báo cáo, lợi nhuận
    public const int Admin = 32;         // nhân viên, cài đặt, kho, chi phí
    public const int All = 63;
}

public class ShopSettings
{
    public int Id { get; set; } = 1;
    public string ShopName { get; set; } = "Quán của tôi";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Wifi { get; set; } = "";
    public double VatPct { get; set; }
    public double ServicePct { get; set; }
    public int RoundTo { get; set; } = 500;          // 0 = không làm tròn
    public double MemberDiscountPct { get; set; } = 5;
    public string BankBin { get; set; } = "";
    public string BankName { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankOwner { get; set; } = "";
    public bool QrOrderEnabled { get; set; } = true;
    public bool QrAutoAccept { get; set; }
    public bool CustomerCanCancel { get; set; } = true;
    public bool OnlineBooking { get; set; } = true;
    public int HoldMinutes { get; set; } = 15;
    public double WasteAllowPct { get; set; } = 3;
    public double ForecastBufferPct { get; set; } = 10;
    public string PublicBaseUrl { get; set; } = "";  // trống = tự lấy IP mạng LAN
    public int BackupHour { get; set; } = 23;
    public string PrinterReceipt { get; set; } = "";   // máy in hoá đơn (trống = máy in mặc định)
    public string PrinterKitchen { get; set; } = "";   // máy in phiếu bếp
    public string PrinterBar { get; set; } = "";       // máy in phiếu pha chế
    public bool PrintPreview { get; set; }             // xem trước rồi mới in
    public bool AutoPrintKitchen { get; set; } = true; // gửi bếp là in phiếu luôn
    public DateTime? LastBackup { get; set; }
}

public class Area { public int Id { get; set; } public string Name { get; set; } = ""; public int Sort { get; set; } }

public class DiningTable
{
    public int Id { get; set; }
    public int AreaId { get; set; }
    public string Name { get; set; } = "";
    public int Seats { get; set; } = 4;
    public string Token { get; set; } = "";
    public int Sort { get; set; }
    public bool Active { get; set; } = true;
}

public class Category { public int Id { get; set; } public string Name { get; set; } = ""; public int Sort { get; set; } }

public class MenuItem
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public long Price { get; set; }
    public string Station { get; set; } = "bar"; // bar | kitchen
    public bool ShowOnQr { get; set; } = true;
    public bool Takeaway { get; set; } = true;
    public bool OutOfStock { get; set; }
    public bool Active { get; set; } = true;
    public string? Image { get; set; }
    public int Sort { get; set; }
    public string? UpdatedBy { get; set; }
}

public class ItemSize { public int Id { get; set; } public int MenuItemId { get; set; } public string Name { get; set; } = ""; public long Extra { get; set; } public int Sort { get; set; } }
public class ItemOption { public int Id { get; set; } public int MenuItemId { get; set; } public string Name { get; set; } = ""; public long Extra { get; set; } }

public class Staff
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Role { get; set; } = "Phục vụ";
    public string PinHash { get; set; } = "";
    public int Perms { get; set; }
    public long HourlyWage { get; set; }
    public bool Active { get; set; } = true;
    public DateTime StartDate { get; set; } = DateTime.Today;
}

public class ShiftPlan { public int Id { get; set; } public int StaffId { get; set; } public DateTime Date { get; set; } public string Label { get; set; } = ""; public string Start { get; set; } = ""; public string End { get; set; } = ""; }
public class TimeEntry { public int Id { get; set; } public int StaffId { get; set; } public DateTime In { get; set; } public DateTime? Out { get; set; } }
public class Session { public string Id { get; set; } = ""; public int StaffId { get; set; } public DateTime Created { get; set; } }

public class Order
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public int? TableId { get; set; }
    public string TableName { get; set; } = "";
    public string Status { get; set; } = "open"; // open | paid | cancelled
    public int Guests { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.Now;
    public DateTime? ClosedAt { get; set; }
    public string OpenedBy { get; set; } = "";
    public string Cashier { get; set; } = "";
    public bool Member { get; set; }
    public double DiscountPct { get; set; }
    public long DiscountAmount { get; set; }
    public long Subtotal { get; set; }
    public long Discount { get; set; }
    public long ServiceFee { get; set; }
    public long Vat { get; set; }
    public long Rounding { get; set; }
    public long Total { get; set; }
    public long Cost { get; set; }
    public string PayMethod { get; set; } = "";
    public long CashGiven { get; set; }
    public string Note { get; set; } = "";
    public int? ReservationId { get; set; }
    public bool PrintRequested { get; set; }
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int MenuItemId { get; set; }
    public int? SizeId { get; set; }
    public string Name { get; set; } = "";
    public string SizeName { get; set; } = "";
    public string Options { get; set; } = "";
    public long UnitPrice { get; set; }
    public double Qty { get; set; }
    public string Note { get; set; } = "";
    public string Status { get; set; } = "new"; // new | sent
    public string Station { get; set; } = "bar";
    public string Source { get; set; } = "pos";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SentAt { get; set; }
    public long UnitCost { get; set; }
}

public class MobileOrder
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public int TableId { get; set; }
    public string TableName { get; set; } = "";
    public string Status { get; set; } = "pending"; // pending | accepted | rejected | cancelled | done
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Note { get; set; } = "";
    public string PayPref { get; set; } = "counter";
    public string ItemsJson { get; set; } = "[]";
    public long Total { get; set; }
    public string Reason { get; set; } = "";
    public int? OrderId { get; set; }
    public string ClientKey { get; set; } = "";
}

public class CancelLog
{
    public int Id { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
    public int? OrderId { get; set; }
    public string OrderCode { get; set; } = "";
    public string TableName { get; set; } = "";
    public string ItemsText { get; set; } = "";
    public long Amount { get; set; }
    public string Reason { get; set; } = "";
    public string Note { get; set; } = "";
    public string ByName { get; set; } = "";
    public string Approver { get; set; } = "";
    public bool WasSent { get; set; }
    public string Source { get; set; } = "pos"; // pos | phone
}

public class Reservation
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public DateTime Time { get; set; }
    public int People { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Note { get; set; } = "";
    public string Source { get; set; } = "Website";
    public string Status { get; set; } = "pending"; // pending | confirmed | arrived | noshow | cancelled
    public string TableIds { get; set; } = "";
    public long Deposit { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? OrderId { get; set; }
}

public class Supplier { public int Id { get; set; } public string Name { get; set; } = ""; public string Phone { get; set; } = ""; public string Note { get; set; } = ""; }

public class Ingredient
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public string Unit { get; set; } = "kg";        // đơn vị kho
    public string RecipeUnit { get; set; } = "g";   // đơn vị trong công thức
    public double Factor { get; set; } = 1000;      // 1 đơn vị kho = Factor đơn vị công thức
    public double Stock { get; set; }
    public double MinStock { get; set; }
    public long LastPrice { get; set; }             // giá / 1 đơn vị kho
    public double PackSize { get; set; } = 1;       // mua theo bội số (đơn vị kho)
    public string PackName { get; set; } = "";
    public int? SupplierId { get; set; }
    public bool Active { get; set; } = true;
}

public class RecipeLine { public int Id { get; set; } public int MenuItemId { get; set; } public int? SizeId { get; set; } public int IngredientId { get; set; } public double Qty { get; set; } }

public class StockReceipt
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Now;
    public int? SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public long Total { get; set; }
    public long Paid { get; set; }
    public string Note { get; set; } = "";
    public string Status { get; set; } = "done"; // draft | done
    public string? Image { get; set; }
}
public class StockReceiptLine { public int Id { get; set; } public int ReceiptId { get; set; } public int IngredientId { get; set; } public double Qty { get; set; } public long UnitPrice { get; set; } }

public class StockMove
{
    public int Id { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
    public int IngredientId { get; set; }
    public string Type { get; set; } = ""; // receipt | sale | waste | adjust
    public double Qty { get; set; }        // có dấu, đơn vị kho
    public long UnitCost { get; set; }
    public string Ref { get; set; } = "";
    public string ByName { get; set; } = "";
}

public class Expense
{
    public int Id { get; set; }
    public string Kind { get; set; } = "extra"; // fixed | extra
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public long Amount { get; set; }
    public DateTime Date { get; set; } = DateTime.Today;
    public string How { get; set; } = "";
    public string Source { get; set; } = "";
    public string ByName { get; set; } = "";
    public bool Active { get; set; } = true;
}

public class Counter { public string Id { get; set; } = ""; public int Value { get; set; } }
