using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace QuanLyQuan.Data;

public class AppDb : DbContext
{
    public AppDb(DbContextOptions<AppDb> o) : base(o) { }

    public DbSet<ShopSettings> Settings => Set<ShopSettings>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<ItemSize> Sizes => Set<ItemSize>();
    public DbSet<ItemOption> Options => Set<ItemOption>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<ShiftPlan> Shifts => Set<ShiftPlan>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<MobileOrder> MobileOrders => Set<MobileOrder>();
    public DbSet<CancelLog> CancelLogs => Set<CancelLog>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<RecipeLine> Recipes => Set<RecipeLine>();
    public DbSet<StockReceipt> Receipts => Set<StockReceipt>();
    public DbSet<StockReceiptLine> ReceiptLines => Set<StockReceiptLine>();
    public DbSet<StockMove> StockMoves => Set<StockMove>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Counter> Counters => Set<Counter>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ShopSettings>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<Session>().HasKey(x => x.Id);
        b.Entity<Counter>().HasKey(x => x.Id);
        b.Entity<OrderItem>().HasIndex(x => x.OrderId);
        b.Entity<Order>().HasIndex(x => new { x.Status, x.ClosedAt });
        b.Entity<StockMove>().HasIndex(x => x.Time);
        b.Entity<DiningTable>().HasIndex(x => x.Token).IsUnique();
    }

    public async Task<string> NextCode(string prefix)
    {
        var c = await Counters.FindAsync(prefix);
        if (c == null) { c = new Counter { Id = prefix, Value = 0 }; Counters.Add(c); }
        c.Value++;
        await SaveChangesAsync();
        return $"{prefix}-{c.Value:0000}";
    }

    public async Task<ShopSettings> GetSettings()
    {
        var s = await Settings.FindAsync(1);
        if (s == null) { s = new ShopSettings(); Settings.Add(s); await SaveChangesAsync(); }
        return s;
    }

    public static string HashPin(string pin)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("qlq-salt::" + pin.Trim()));
        return Convert.ToHexString(bytes);
    }

    public static string NewToken(int len = 8)
    {
        const string chars = "abcdefghijkmnpqrstuvwxyz23456789";
        var r = RandomNumberGenerator.GetBytes(len);
        return new string(r.Select(x => chars[x % chars.Length]).ToArray());
    }
}
