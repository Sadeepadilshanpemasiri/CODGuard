using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations(IWorkspace workspace, IBusinessWriteAccess? access = null)
{
    private GuardDbContext Open() => Database.Open(workspace.DataPath);
    public BusinessSettings? Profile() => workspace.Load();

    private T Write<T>(Func<GuardDbContext, T> action, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        access?.RequireWrite();
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        var result = action(db);
        db.SaveChanges();
        cancellation.ThrowIfCancellationRequested();
        transaction.Commit();
        return result;
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new ArgumentException(message);
    }
    private static string Required(string value, string label)
    {
        Require(!string.IsNullOrWhiteSpace(value), label + " is required.");
        Require(value.Length <= 200, label + " is too long.");
        return value.Trim();
    }
    private static void Audit(GuardDbContext db, string type, long id, string action) =>
        db.AuditLogs.Add(new AuditLog { Event = action, EntityType = type, EntityId = id });

    public IReadOnlyList<Customer> Customers(string search = "")
    {
        using var db = Open();
        return db.Customers.AsNoTracking().Where(x => x.Name.Contains(search) || x.Phone.Contains(search) || x.NormalizedPhone.Contains(search))
            .OrderBy(x => x.Name).ThenBy(x => x.Id).ToList();
    }
    public IReadOnlyList<Product> Products(string search = "")
    {
        using var db = Open();
        return db.Products.AsNoTracking().Where(x => x.Name.Contains(search) || x.Sku.Contains(search) || x.Category.Contains(search))
            .OrderBy(x => x.Name).ThenBy(x => x.Sku).Select(x=>new Product { Id=x.Id,Sku=x.Sku,Name=x.Name,Category=x.Category,Variant=x.Variant,
                Supplier=x.Supplier,UnitCostMinor=x.UnitCostMinor,UnitPriceMinor=x.UnitPriceMinor,Active=x.Active,ReorderLevel=x.ReorderLevel }).ToList();
    }
    public Product Product(long id)
    {
        using var db=Open();return db.Products.AsNoTracking().Single(x=>x.Id==id);
    }
    public IReadOnlyList<CourierCompany> Couriers()
    {
        using var db = Open();
        return db.CourierCompanies.AsNoTracking().OrderBy(x => x.Name).ToList();
    }

    public long SaveCustomer(CustomerInput input) => Write(db => SaveCustomer(db, input));
    private static long SaveCustomer(GuardDbContext db, CustomerInput input)
    {
        var name = Required(input.Name, "Customer name");
        var phone = BusinessRules.NormalizePhone(input.Phone);
        var alternate = string.IsNullOrWhiteSpace(input.AlternatePhone) ? "" : BusinessRules.NormalizePhone(input.AlternatePhone);
        Require(alternate != phone, "Alternate phone must differ from primary phone.");
        var numbers = new HashSet<string>(StringComparer.Ordinal) { phone };
        if (alternate.Length > 0) numbers.Add(alternate);
        var candidates = db.Customers.AsNoTracking().Where(c => c.Id != input.Id);
        var duplicate = candidates.Any(c => numbers.Contains(c.NormalizedPhone) || numbers.Contains(c.NormalizedAlternatePhone))
            || candidates.Where(c => c.NormalizedPhone == "").AsEnumerable().Any(c =>
                numbers.Contains(NormalizeLegacy(c.Phone)) || numbers.Contains(NormalizeLegacy(c.AlternatePhone)));
        Require(!duplicate, "A customer with this phone already exists. Select the existing customer.");
        var row = input.Id == 0 ? new Customer() : db.Customers.Single(x => x.Id == input.Id);
        if (input.Id == 0) db.Customers.Add(row);
        row.Name = name; row.Phone = input.Phone.Trim(); row.NormalizedPhone = phone;
        row.AlternatePhone = input.AlternatePhone.Trim(); row.NormalizedAlternatePhone = alternate;
        row.Address = input.Address.Trim(); row.District = input.District.Trim(); row.City = input.City.Trim();
        row.Notes = input.Notes.Trim(); row.UpdatedUtc = DateTime.UtcNow;
        db.SaveChanges(); Audit(db, "Customer", row.Id, "CustomerSaved");
        return row.Id;
    }
    private static string NormalizeLegacy(string value)
    {
        try { return BusinessRules.NormalizePhone(value); }
        catch (ArgumentException) { return ""; }
    }
    public Customer? FindCustomerByPhone(string phone)
    {
        var normalized = BusinessRules.NormalizePhone(phone);
        using var db = Open();
        return FindCustomer(db, normalized);
    }
    public IReadOnlyList<CustomerAddress> Addresses(long customerId)
    {
        using var db=Open();
        return db.CustomerAddresses.AsNoTracking().Where(x=>x.CustomerId==customerId).OrderBy(x=>x.Label).ToList();
    }
    public long SaveAddress(CustomerAddressInput input) => Write(db =>
    {
        Require(db.Customers.Any(c=>c.Id==input.CustomerId),"Select a saved customer.");
        var label=Required(input.Label,"Address label");
        Require(!string.Equals(label,"Primary",StringComparison.OrdinalIgnoreCase),"Primary is reserved for the profile address.");
        Require(!db.CustomerAddresses.Any(x=>x.CustomerId==input.CustomerId&&x.Id!=input.Id&&x.Label==label),"Address label already exists for this customer.");
        var address=input.Id==0?new CustomerAddress{CustomerId=input.CustomerId}:db.CustomerAddresses.Single(x=>x.Id==input.Id&&x.CustomerId==input.CustomerId);
        if(input.Id==0)db.CustomerAddresses.Add(address);
        address.Label=label;address.Address=Required(input.Address,"Delivery address");address.District=Required(input.District,"District");
        address.City=Required(input.City,"City");address.UpdatedUtc=DateTime.UtcNow;
        db.SaveChanges();Audit(db,"CustomerAddress",address.Id,"CustomerAddressSaved");return address.Id;
    });
    private static Customer? FindCustomer(GuardDbContext db, string normalized) =>
        db.Customers.AsNoTracking().FirstOrDefault(x => x.NormalizedPhone == normalized || x.NormalizedAlternatePhone == normalized)
        ?? db.Customers.AsNoTracking().Where(x=>x.NormalizedPhone=="").AsEnumerable().FirstOrDefault(x =>
            NormalizeLegacy(x.Phone) == normalized || NormalizeLegacy(x.AlternatePhone) == normalized);

    public long SaveProduct(ProductInput input) => Write(db => SaveProduct(db, input));
    private static long SaveProduct(GuardDbContext db, ProductInput input)
    {
        var sku = Required(input.Sku, "SKU"); var name = Required(input.Name, "Product name");
        Require(input.ReorderLevel >= 0, "Reorder level must be nonnegative.");
        Require(input.Image is null || input.Image.Length <= 5 * 1024 * 1024, "Product image must be smaller than 5 MB.");
        Require(!db.Products.Any(p => p.Id != input.Id && p.Sku.ToUpper() == sku.ToUpperInvariant()), "SKU already exists.");
        var row = input.Id == 0 ? new Product() : db.Products.Single(x => x.Id == input.Id);
        if (input.Id == 0) db.Products.Add(row);
        row.Sku = sku; row.Name = name; row.Category = input.Category.Trim(); row.Variant = input.Variant.Trim();
        row.Supplier = input.Supplier.Trim(); row.UnitCostMinor = BusinessRules.NonnegativeMoney(input.Cost);
        row.UnitPriceMinor = BusinessRules.NonnegativeMoney(input.Price); row.ReorderLevel = input.ReorderLevel;
        row.Active = input.Active; row.Image = input.Image; row.UpdatedUtc = DateTime.UtcNow;
        db.SaveChanges(); Audit(db, "Product", row.Id, "ProductSaved");
        return row.Id;
    }
    public long SaveCourier(CourierInput input) => Write(db =>
    {
        var name = Required(input.Name, "Courier name");
        Require(input.SettlementDays >= 0 && input.SettlementDays <= 365, "Settlement period must be 0–365 days.");
        Require(!db.CourierCompanies.Any(x => x.Id != input.Id && x.Name.ToUpper() == name.ToUpperInvariant()), "Courier name already exists.");
        var row = input.Id == 0 ? new CourierCompany() : db.CourierCompanies.Single(x => x.Id == input.Id);
        if (input.Id == 0) db.CourierCompanies.Add(row);
        row.Name = name; row.Contact = input.Contact.Trim(); row.DeliveryChargeMinor = BusinessRules.NonnegativeMoney(input.DeliveryCharge);
        row.ReturnChargeMinor = BusinessRules.NonnegativeMoney(input.ReturnCharge); row.CodFeeMinor = BusinessRules.NonnegativeMoney(input.CodFee);
        row.SettlementDays = input.SettlementDays; row.Notes = input.Notes.Trim(); row.UpdatedUtc = DateTime.UtcNow;
        db.SaveChanges(); Audit(db, "CourierCompany", row.Id, "CourierSaved"); return row.Id;
    });

    private static (int OnHand, int Reserved) Balance(GuardDbContext db, long productId)
    {
        var entries = db.InventoryTransactions.Where(x => x.ProductId == productId);
        return (entries.Sum(x => x.StockDelta), entries.Sum(x => x.ReservedDelta));
    }
    public IReadOnlyList<StockRow> Stock()
    {
        using var db = Open();
        var totals = db.InventoryTransactions.GroupBy(x => x.ProductId)
            .Select(g => new { Id = g.Key, Stock = g.Sum(x => x.StockDelta), Reserved = g.Sum(x => x.ReservedDelta) }).ToDictionary(x => x.Id);
        return db.Products.AsNoTracking().OrderBy(x => x.Name).Select(x=>new {x.Id,x.Sku,x.Name,x.ReorderLevel}).AsEnumerable().Select(p =>
        {
            var total = totals.GetValueOrDefault(p.Id);
            return new StockRow(p.Id, p.Sku, p.Name, total?.Stock ?? 0, total?.Reserved ?? 0, p.ReorderLevel);
        }).ToList();
    }
    public OperationsSummary Dashboard()
    {
        using var db=Open();
        return new(db.Orders.Count(x=>x.Status=="Draft"),db.Shipments.Count(x=>x.Status=="Pending Dispatch"),
            db.Orders.Count(x=>x.Status=="Delivered"),Stock().Count(x=>x.LowStock));
    }
    public IReadOnlyList<InventoryTransaction> Movements(long productId)
    {
        using var db = Open();
        return db.InventoryTransactions.AsNoTracking().Where(x => x.ProductId == productId).OrderByDescending(x => x.Id).ToList();
    }
    private static void Move(GuardDbContext db, long productId, int quantity, int stockDelta, int reservedDelta,
        string reason, long? orderId = null, long? shipmentId = null)
    {
        var (stock, reserved) = Balance(db, productId);
        checked
        {
            Require(stock + stockDelta >= 0 && reserved + reservedDelta >= 0 &&
                stock + stockDelta >= reserved + reservedDelta, "Insufficient available stock or invalid reservation.");
        }
        db.InventoryTransactions.Add(new InventoryTransaction
        {
            ProductId = productId, Quantity = quantity, StockDelta = stockDelta, ReservedDelta = reservedDelta,
            Reason = reason, OrderId = orderId, ShipmentId = shipmentId
        });
        db.SaveChanges();
    }
    public void AdjustStock(long productId, string kind, int quantity, string notes) => Write(db =>
    {
        Require(BusinessRules.ManualMovements.Contains(kind), "Choose a valid inventory movement.");
        Require(quantity != 0 && (kind == "Stock Adjustment" || quantity > 0), "Enter a valid nonzero quantity.");
        Require(db.Products.Any(x => x.Id == productId), "Choose a product.");
        if (kind == "Opening Stock") Require(!db.InventoryTransactions.Any(x => x.ProductId == productId), "Opening stock is only allowed before other movements.");
        if (kind == "Stock Adjustment") Required(notes, "Adjustment reason");
        Move(db, productId, quantity, quantity, 0, kind + (string.IsNullOrWhiteSpace(notes) ? "" : " · " + notes.Trim()));
        return true;
    });

    public long SaveDraft(OrderDraft draft) => Write(db => SaveDraft(db, draft));
    private static long SaveDraft(GuardDbContext db, OrderDraft draft)
    {
        Require(draft.Date != default, "Order date is required.");
        Require(BusinessRules.Channels.Contains(draft.Channel), "Choose a sales channel.");
        Require(db.Customers.Any(x => x.Id == draft.CustomerId), "Select a customer.");
        var name = Required(draft.Name, "Customer name");
        BusinessRules.NormalizePhone(draft.Phone);
        Required(draft.Address, "Delivery address"); Required(draft.District, "District"); Required(draft.City, "City");
        var row = draft.Id == 0 ? new Order() : db.Orders.Single(x => x.Id == draft.Id);
        Require(draft.Id == 0 || row.Managed && row.Status == "Draft", "Only managed order drafts can be edited.");
        Require(draft.Lines.Select(x => x.ProductId).Distinct().Count() == draft.Lines.Count, "Combine duplicate product lines.");
        var old = draft.Id == 0 ? [] : db.OrderItems.Where(x => x.OrderId == row.Id).ToList();
        var lines = new List<OrderItem>();
        foreach (var line in draft.Lines)
        {
            var product = db.Products.SingleOrDefault(x => x.Id == line.ProductId) ?? throw new ArgumentException("Choose a product.");
            var prior = old.FirstOrDefault(x => x.ProductId == line.ProductId);
            Require(product.Active || prior is not null, "Inactive products cannot be added.");
            lines.Add(new OrderItem { ProductId = product.Id, Quantity = line.Quantity,
                UnitPriceMinor = BusinessRules.NonnegativeMoney(line.Price), UnitCostMinor = prior?.UnitCostMinor ?? product.UnitCostMinor,
                ProductName = prior?.ProductName ?? product.Name, Sku = prior?.Sku ?? product.Sku, Variant = prior?.Variant ?? product.Variant });
        }
        var totals = BusinessRules.Calculate(lines.Select(x => new OrderPriceLine(x.Quantity,
            Money.FromMinorUnits(x.UnitPriceMinor), Money.FromMinorUnits(x.UnitCostMinor))), draft.Discount, draft.Delivery, draft.Advance, draft.PaymentMethod);
        var reference = draft.ImportReference.Trim();
        if (reference.Length > 0)
            Require(!db.Orders.Any(x => x.Id != draft.Id && (x.ImportReference.ToUpper() == reference.ToUpperInvariant() ||
                x.OrderNumber.ToUpper() == reference.ToUpperInvariant())), "Order import reference already exists.");
        if (draft.Id == 0)
        {
            var next = (db.Orders.Max(x => (long?)x.Id) ?? 0) + 1;
            row.OrderNumber = $"CG-{draft.Date:yyyyMMdd}-{next:D6}";
            row.Status = "Draft"; row.Managed = true; db.Orders.Add(row);
        }
        row.CustomerId = draft.CustomerId; row.OrderDate = draft.Date.Date; row.CustomerName = name;
        row.CustomerPhone = draft.Phone.Trim(); row.DeliveryAddress = draft.Address.Trim(); row.District = draft.District.Trim(); row.City = draft.City.Trim();
        row.Channel = draft.Channel; row.PaymentMethod = draft.PaymentMethod; row.DiscountMinor = totals.DiscountMinor;
        row.DeliveryChargeMinor = totals.DeliveryMinor; row.AdvanceMinor = totals.AdvanceMinor;
        row.ActualCourierChargeMinor = BusinessRules.NonnegativeMoney(draft.ActualCourierCharge); row.Notes = draft.Notes.Trim();
        row.ImportReference = draft.Id == 0 ? reference : row.ImportReference; row.UpdatedUtc = DateTime.UtcNow;
        db.SaveChanges();
        db.OrderItems.RemoveRange(old);
        foreach (var line in lines) { line.OrderId = row.Id; db.OrderItems.Add(line); }
        if (draft.Id == 0) History(db, row.Id, null, "Order", "", "Draft", "Order created");
        Audit(db, "Order", row.Id, "DraftSaved"); db.SaveChanges();
        return row.Id;
    }

    private static OrderTotals Totals(Order order, IEnumerable<OrderItem> lines)
    {
        if (!order.Managed && !lines.Any()) return new(0, 0, 0, 0, 0, 0, 0, 0);
        return BusinessRules.Calculate(lines.Select(x => new OrderPriceLine(x.Quantity, Money.FromMinorUnits(x.UnitPriceMinor),
            Money.FromMinorUnits(x.UnitCostMinor))), Money.FromMinorUnits(order.DiscountMinor), Money.FromMinorUnits(order.DeliveryChargeMinor),
            Money.FromMinorUnits(order.AdvanceMinor), order.PaymentMethod);
    }
    public OrderDetail Detail(long id)
    {
        using var db = Open();
        var order = db.Orders.AsNoTracking().Single(x => x.Id == id);
        var lines = db.OrderItems.AsNoTracking().Where(x => x.OrderId == id).ToList();
        var shipments = db.Shipments.AsNoTracking().Where(x => x.OrderId == id).ToList();
        foreach (var shipment in shipments) shipment.SettlementStatus = Settlement(db, shipment);
        return new(order, lines, shipments,
            db.StatusHistories.AsNoTracking().Where(x => x.OrderId == id).OrderBy(x => x.Id).ToList(), Totals(order, lines));
    }
    public OrderPage Orders(OrderFilter filter)
    {
        using var db = Open();
        var query = db.Orders.AsNoTracking().Where(x => x.OrderNumber.Contains(filter.Search) || x.CustomerName.Contains(filter.Search) || x.CustomerPhone.Contains(filter.Search));
        if (filter.From is DateTime from) query = query.Where(x => x.OrderDate >= from.Date);
        if (filter.To is DateTime to) query = query.Where(x => x.OrderDate < to.Date.AddDays(1));
        if (filter.CourierId is long courier) query = query.Where(x => db.Shipments.Any(s => s.OrderId == x.Id && s.CourierCompanyId == courier));
        if (!string.IsNullOrEmpty(filter.Status)) query = query.Where(x => x.Status == filter.Status || db.Shipments.Any(s => s.OrderId == x.Id && s.Status == filter.Status));
        if (!string.IsNullOrEmpty(filter.Channel)) query = query.Where(x => x.Channel == filter.Channel);
        var total = query.Count();
        var orders = query.OrderByDescending(x => x.OrderDate).ThenByDescending(x => x.Id).Skip(Math.Max(0, filter.Page) * 50).Take(50).ToList();
        return new(Rows(db, orders), total);
    }
    private static IReadOnlyList<OrderRow> Rows(GuardDbContext db, IReadOnlyList<Order> orders)
    {
        var ids = orders.Select(x => x.Id).ToArray();
        var lines = db.OrderItems.AsNoTracking().Where(x => ids.Contains(x.OrderId)).ToList().ToLookup(x => x.OrderId);
        var ships = db.Shipments.AsNoTracking().Where(x => ids.Contains(x.OrderId)).ToList().ToLookup(x => x.OrderId);
        var couriers = db.CourierCompanies.AsNoTracking().ToDictionary(x => x.Id, x => x.Name);
        return orders.Select(o =>
        {
            var totals = Totals(o, lines[o.Id]);
            var shipment = ships[o.Id].OrderByDescending(x => x.Id).FirstOrDefault();
            return new OrderRow(o.Id, o.OrderNumber, o.OrderDate, o.CustomerName, o.CustomerPhone, o.Channel,
                o.Status, shipment is null ? "" : couriers.GetValueOrDefault(shipment.CourierCompanyId, ""),
                Money.FromMinorUnits(totals.TotalMinor), Money.FromMinorUnits(o.Managed ? totals.CodMinor : ships[o.Id].Sum(x=>x.CodAmountMinor)),
                shipment?.Status ?? "", shipment is null ? "" : Settlement(db, shipment));
        }).ToList();
    }
    public CustomerHistory CustomerHistory(long id)
    {
        using var db = Open();
        var orders = db.Orders.AsNoTracking().Where(x => x.CustomerId == id).OrderByDescending(x => x.OrderDate).ToList();
        var rows = Rows(db, orders);
        var credit = orders.Where(x => x.PaymentMethod == "Credit" && x.Status == "Delivered").Sum(o =>
            Totals(o, db.OrderItems.AsNoTracking().Where(x => x.OrderId == o.Id).ToList()).CustomerBalanceMinor);
        return new(rows, orders.Count(x => x.Status == "Delivered"), orders.Count(x => x.Status == "Returned"), Money.FromMinorUnits(credit));
    }
}

