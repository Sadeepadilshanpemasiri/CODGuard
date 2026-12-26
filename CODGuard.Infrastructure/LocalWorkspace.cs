using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed class LocalWorkspace : IWorkspace
{
    private readonly string root;
    private readonly IBusinessWriteAccess? access;
    private string ModePath => Path.Combine(root, "demo.mode");
    public bool IsDemo { get; private set; }
    public string DataPath => PathFor(IsDemo);

    public LocalWorkspace(string root,IBusinessWriteAccess? access=null)
    {
        this.root = Path.GetFullPath(root);
        this.access=access;
        Directory.CreateDirectory(this.root);
        IsDemo = File.Exists(ModePath);
        Database.Initialize(DataPath);
    }

    private string PathFor(bool demo) => Path.Combine(root, demo ? "demo.sqlite" : "business.sqlite");

    public BusinessSettings? Load()
    {
        using var db = Database.Open(DataPath);
        var profile = db.BusinessProfiles.AsNoTracking().SingleOrDefault();
        if (profile is null) return null;
        var settings = db.Settings.AsNoTracking().Single(x => x.BusinessProfileId == profile.Id);
        return new(profile.Name, profile.OwnerName, profile.Phone, profile.Email,
            settings.Language, settings.Theme, settings.BackupPath);
    }

    public void Setup(BusinessSettings settings, string courier, bool demo)
    {
        settings.Validate();
        access?.RequireWrite();
        if (courier.Length > 200) throw new ValidationException("FieldTooLong");
        if (Load() is not null) throw new InvalidOperationException("Workspace already configured.");
        var path = PathFor(demo);
        Database.Initialize(path);
        using var db = Database.Open(path);
        using var transaction = db.Database.BeginTransaction();
        var existing = db.BusinessProfiles.SingleOrDefault();
        if (existing is null)
        {
            var profile = new BusinessProfile();
            ApplyProfile(profile, settings);
            db.BusinessProfiles.Add(profile);
            db.SaveChanges();
            var preferences = new Setting { BusinessProfileId = profile.Id };
            ApplySettings(preferences, settings);
            db.Settings.Add(preferences);
            db.Users.Add(new User { BusinessProfileId = profile.Id, DisplayName = settings.Owner.Trim() });
            if (!string.IsNullOrWhiteSpace(courier))
                db.CourierCompanies.Add(new CourierCompany { Name = courier.Trim() });
            db.SaveChanges();
            if (demo) SeedDemo(db);
            db.AuditLogs.Add(new AuditLog { Event = "WorkspaceCreated", EntityType = "BusinessProfile", EntityId = profile.Id });
            db.SaveChanges();
        }
        else
        {
            if (!demo) throw new InvalidOperationException("Workspace already configured.");
            ApplyProfile(existing, settings);
            ApplySettings(db.Settings.Single(x => x.BusinessProfileId == existing.Id), settings);
            var owner = db.Users.Single(x => x.BusinessProfileId == existing.Id);
            owner.DisplayName = existing.OwnerName;
            owner.UpdatedUtc = DateTime.UtcNow;
            var courierName = courier.Trim();
            if (courierName.Length > 0 && !db.CourierCompanies.Any(x => x.Name == courierName))
                db.CourierCompanies.Add(new CourierCompany { Name = courierName });
            db.SaveChanges();
        }
        transaction.Commit();
        if (demo)
        {
            File.WriteAllText(ModePath + ".tmp", "demo");
            File.Move(ModePath + ".tmp", ModePath, overwrite: true);
            IsDemo = true;
        }
        else if (IsDemo)
        {
            File.Delete(ModePath);
            IsDemo = false;
        }
    }

    public void Save(BusinessSettings settings)
    {
        settings.Validate();
        using var db = Database.Open(DataPath);
        var profile = db.BusinessProfiles.Single();
        var preferences = db.Settings.Single(x => x.BusinessProfileId == profile.Id);
        var owner = db.Users.Single(x => x.BusinessProfileId == profile.Id);
        if(profile.Name!=settings.Name.Trim()||profile.OwnerName!=settings.Owner.Trim()||profile.Phone!=settings.Phone.Trim()||profile.Email!=settings.Email.Trim())
            access?.RequireWrite();
        ApplyProfile(profile, settings);
        ApplySettings(preferences, settings);
        owner.DisplayName = profile.OwnerName;
        owner.UpdatedUtc = DateTime.UtcNow;
        db.AuditLogs.Add(new AuditLog { Event = "SettingsSaved", EntityType = "BusinessProfile", EntityId = profile.Id });
        db.SaveChanges();
    }

    public DashboardSummary Summary()
    {
        using var db = Database.Open(DataPath);
        return new(db.Orders.Count(), db.Shipments.Count(), db.CourierCompanies.Count(), db.Customers.Count());
    }

    public void ExitDemo()
    {
        if (!IsDemo) return;
        Database.Initialize(PathFor(false));
        File.Delete(ModePath);
        IsDemo = false;
    }

    private static void ApplyProfile(BusinessProfile profile, BusinessSettings settings)
    {
        profile.Name = settings.Name.Trim();
        profile.OwnerName = settings.Owner.Trim();
        profile.Phone = settings.Phone.Trim();
        profile.Email = settings.Email.Trim();
        profile.UpdatedUtc = DateTime.UtcNow;
    }

    private static void ApplySettings(Setting row, BusinessSettings settings)
    {
        row.Language = settings.Language;
        row.Theme = settings.Theme;
        row.Currency = Money.Currency;
        row.TimeZone = "Asia/Colombo";
        row.BackupPath = settings.BackupPath;
        row.UpdatedUtc = DateTime.UtcNow;
    }

    private static void SeedDemo(GuardDbContext db)
    {
        var courier = db.CourierCompanies.FirstOrDefault() ?? new CourierCompany { Name = "Sample Courier" };
        if (courier.Id == 0) db.CourierCompanies.Add(courier);
        var customer = new Customer { Name = "Sample Customer", Phone = "0710000000", NormalizedPhone = "+94710000000", Address = "Sample address", District = "Colombo", City = "Colombo" };
        var product = new Product { Name = "Sample Tote", Sku = "DEMO-001", UnitPriceMinor = Money.ToMinorUnits(1500m), UnitCostMinor = Money.ToMinorUnits(800m) };
        db.Customers.Add(customer);
        db.Products.Add(product);
        db.SaveChanges();
        var order = new Order { CustomerId = customer.Id, OrderNumber = "DEMO-001", Status = "Processing", OrderDate = BusinessRules.BusinessDate,
            CustomerName = customer.Name, CustomerPhone = customer.Phone, DeliveryAddress = customer.Address, District = customer.District, City = customer.City, Managed = true };
        db.Orders.Add(order);
        db.SaveChanges();
        var item = new OrderItem { OrderId = order.Id, ProductId = product.Id, Quantity = 1, UnitPriceMinor = product.UnitPriceMinor, UnitCostMinor = product.UnitCostMinor, ProductName = product.Name, Sku = product.Sku };
        var shipment = new Shipment { OrderId = order.Id, CourierCompanyId = courier.Id, TrackingNumber = "DEMO-TRACK-001", Status = "Dispatched", CodAmountMinor = product.UnitPriceMinor, DispatchedUtc = DateTime.UtcNow };
        db.OrderItems.Add(item); db.Shipments.Add(shipment); db.SaveChanges();
        db.ShipmentLines.Add(new ShipmentLine { ShipmentId = shipment.Id, OrderItemId = item.Id, Quantity = 1 });
        db.InventoryTransactions.AddRange(
            new InventoryTransaction { ProductId = product.Id, Quantity = 10, StockDelta = 10, Reason = "Opening Stock" },
            new InventoryTransaction { ProductId = product.Id, Quantity = 1, ReservedDelta = 1, Reason = "Reservation", OrderId = order.Id, ShipmentId = shipment.Id },
            new InventoryTransaction { ProductId = product.Id, Quantity = -1, StockDelta = -1, ReservedDelta = -1, Reason = "Dispatch", OrderId = order.Id, ShipmentId = shipment.Id });
        db.StatusHistories.AddRange(
            new StatusHistory { OrderId = order.Id, Kind = "Order", Current = "Draft", Note = "Demo created" },
            new StatusHistory { OrderId = order.Id, Kind = "Order", Previous = "Draft", Current = "Reserved", Note = "Demo reserved" },
            new StatusHistory { OrderId = order.Id, Kind = "Order", Previous = "Reserved", Current = "Processing", Note = "Demo dispatched" },
            new StatusHistory { OrderId = order.Id, ShipmentId = shipment.Id, Kind = "Shipment", Current = "Pending Dispatch", Note = "Demo shipment" },
            new StatusHistory { OrderId = order.Id, ShipmentId = shipment.Id, Kind = "Shipment", Previous = "Pending Dispatch", Current = "Dispatched", Note = "Demo dispatched" });
        db.SaveChanges();
    }
}
