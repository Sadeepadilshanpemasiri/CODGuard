using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed class GuardDbContext(DbContextOptions<GuardDbContext> options) : DbContext(options)
{
    public DbSet<BusinessProfile> BusinessProfiles => Set<BusinessProfile>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryTransaction> InventoryTransactions => Set<InventoryTransaction>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<CourierCompany> CourierCompanies => Set<CourierCompany>();
    public DbSet<CourierRateRule> CourierRateRules => Set<CourierRateRule>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ReconciliationBatch> ReconciliationBatches => Set<ReconciliationBatch>();
    public DbSet<ReconciliationRecord> ReconciliationRecords => Set<ReconciliationRecord>();
    public DbSet<SettlementPayment> SettlementPayments => Set<SettlementPayment>();
    public DbSet<SettlementAllocation> SettlementAllocations => Set<SettlementAllocation>();
    public DbSet<ParcelReturn> Returns => Set<ParcelReturn>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SchemaVersion> SchemaVersions => Set<SchemaVersion>();
    public DbSet<StatusHistory> StatusHistories => Set<StatusHistory>();
    public DbSet<ShipmentLine> ShipmentLines => Set<ShipmentLine>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<StatementMapping> StatementMappings => Set<StatementMapping>();
    public DbSet<StatementBatch> StatementBatches => Set<StatementBatch>();
    public DbSet<StatementRecord> StatementRecords => Set<StatementRecord>();
    public DbSet<StatementDecision> StatementDecisions => Set<StatementDecision>();
    public DbSet<BankReceipt> BankReceipts => Set<BankReceipt>();
    public DbSet<BankAllocation> BankAllocations => Set<BankAllocation>();
    public DbSet<BankReceiptReversal> BankReceiptReversals => Set<BankReceiptReversal>();
    public DbSet<BankAllocationReversal> BankAllocationReversals => Set<BankAllocationReversal>();
    public DbSet<ExpectedAdjustment> ExpectedAdjustments => Set<ExpectedAdjustment>();
    public DbSet<ReturnLineInspection> ReturnLineInspections => Set<ReturnLineInspection>();
    public DbSet<FinanceRevision> FinanceRevisions => Set<FinanceRevision>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<CommercialSettings>().ToTable("CommercialSettings");
        model.Entity<ReturnLineInspection>().ToTable("ReturnLineInspections");
        model.Entity<FinanceRevision>().ToTable("FinanceRevisions");
        model.Entity<ReturnLineInspection>().HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ReturnLineInspection>().HasOne<Product>().WithMany().HasForeignKey(x=>x.ProductId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ReturnLineInspection>().HasIndex(x=>new{x.ShipmentId,x.ProductId}).IsUnique();
        model.Entity<Expense>().HasOne<Order>().WithMany().HasForeignKey(x=>x.OrderId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Expense>().HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementMapping>().ToTable("StatementMappings");
        model.Entity<StatementBatch>().ToTable("StatementBatches");
        model.Entity<StatementRecord>().ToTable("StatementRecords");
        model.Entity<StatementDecision>().ToTable("StatementDecisions");
        model.Entity<BankReceipt>().ToTable("BankReceipts");
        model.Entity<BankAllocation>().ToTable("BankAllocations");
        model.Entity<BankReceiptReversal>().ToTable("BankReceiptReversals");
        model.Entity<BankAllocationReversal>().ToTable("BankAllocationReversals");
        model.Entity<ExpectedAdjustment>().ToTable("ExpectedAdjustments");
        model.Entity<StatementMapping>().HasOne<CourierCompany>().WithMany().HasForeignKey(x=>x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementBatch>().HasOne<CourierCompany>().WithMany().HasForeignKey(x=>x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementRecord>().HasOne<StatementBatch>().WithMany().HasForeignKey(x=>x.StatementBatchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementRecord>().HasOne<Shipment>().WithMany().HasForeignKey(x=>x.MatchedShipmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementDecision>().HasOne<StatementRecord>().WithMany().HasForeignKey(x=>x.StatementRecordId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BankReceipt>().HasOne<CourierCompany>().WithMany().HasForeignKey(x=>x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BankAllocation>().HasOne<BankReceipt>().WithMany().HasForeignKey(x=>x.BankReceiptId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BankAllocation>().HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BankReceiptReversal>().HasOne<BankReceipt>().WithMany().HasForeignKey(x=>x.BankReceiptId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BankAllocationReversal>().HasOne<BankAllocation>().WithMany().HasForeignKey(x=>x.BankAllocationId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ExpectedAdjustment>().HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<CustomerAddress>(b =>
        {
            b.ToTable("CustomerAddresses");
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CustomerId, x.Label }).IsUnique();
        });
        model.Entity<StatusHistory>(b =>
        {
            b.ToTable("StatusHistories");
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ShipmentLine>(b =>
        {
            b.ToTable("ShipmentLines");
            b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<OrderItem>().WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.ShipmentId, x.OrderItemId }).IsUnique();
        });
        model.Entity<BusinessProfile>(b =>
        {
            b.ToTable("BusinessProfiles");
            b.Property(x => x.Name).IsRequired();
            b.Property(x => x.OwnerName).IsRequired();
            b.Property(x => x.Phone).IsRequired();
            b.Property(x => x.Email).IsRequired();


        });
        model.Entity<User>(b =>
        {
            b.ToTable("Users");
            b.Property(x => x.DisplayName).IsRequired();
            b.HasOne<BusinessProfile>().WithMany().HasForeignKey(x => x.BusinessProfileId).OnDelete(DeleteBehavior.Restrict);

        });
        model.Entity<Setting>(b =>
        {
            b.ToTable("Settings");
            b.Property(x => x.Language).IsRequired();
            b.Property(x => x.Theme).IsRequired();
            b.Property(x => x.Currency).IsRequired();
            b.Property(x => x.TimeZone).IsRequired();
            b.Property(x => x.BackupPath).IsRequired();
            b.HasOne<BusinessProfile>().WithMany().HasForeignKey(x => x.BusinessProfileId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.BusinessProfileId).IsUnique();
        });
        model.Entity<Customer>(b =>
        {
            b.ToTable("Customers");
            b.Property(x => x.Name).IsRequired();
            b.Property(x => x.Phone).IsRequired();
            b.Property(x => x.Address).IsRequired();


        });
        model.Entity<Product>(b =>
        {
            b.ToTable("Products");
            b.Property(x => x.Sku).IsRequired();
            b.Property(x => x.Name).IsRequired();

            b.HasIndex(x => x.Sku).IsUnique();
        });
        model.Entity<InventoryTransaction>(b =>
        {
            b.ToTable("InventoryTransactions");
            b.Property(x => x.Reason).IsRequired();
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

        });
        model.Entity<Order>(b =>
        {
            b.ToTable("Orders");
            b.Property(x => x.OrderNumber).IsRequired();
            b.Property(x => x.Status).IsRequired();
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OrderNumber).IsUnique();
        });
        model.Entity<OrderItem>(b =>
        {
            b.ToTable("OrderItems");

            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

        });
        model.Entity<CourierCompany>(b =>
        {
            b.ToTable("CourierCompanies");
            b.Property(x => x.Name).IsRequired();
            b.Property(x => x.Contact).IsRequired();

            b.HasIndex(x => x.Name).IsUnique();
        });
        model.Entity<CourierRateRule>(b =>
        {
            b.ToTable("CourierRateRules");
            b.Property(x => x.Region).IsRequired();
            b.HasOne<CourierCompany>().WithMany().HasForeignKey(x => x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);

        });
        model.Entity<Shipment>(b =>
        {
            b.ToTable("Shipments");
            b.Property(x => x.TrackingNumber).IsRequired();
            b.Property(x => x.Status).IsRequired();
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CourierCompany>().WithMany().HasForeignKey(x => x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CourierCompanyId, x.TrackingNumber }).IsUnique();
        });
        model.Entity<ReconciliationBatch>(b =>
        {
            b.ToTable("ReconciliationBatches");
            b.Property(x => x.Reference).IsRequired();
            b.HasOne<CourierCompany>().WithMany().HasForeignKey(x => x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CourierCompanyId, x.Reference }).IsUnique();
        });
        model.Entity<ReconciliationRecord>(b =>
        {
            b.ToTable("ReconciliationRecords");

            b.HasOne<ReconciliationBatch>().WithMany().HasForeignKey(x => x.ReconciliationBatchId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.ReconciliationBatchId, x.ShipmentId }).IsUnique();
        });
        model.Entity<SettlementPayment>(b =>
        {
            b.ToTable("SettlementPayments");
            b.Property(x => x.Reference).IsRequired();
            b.HasOne<CourierCompany>().WithMany().HasForeignKey(x => x.CourierCompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CourierCompanyId, x.Reference }).IsUnique();
        });
        model.Entity<SettlementAllocation>(b =>
        {
            b.ToTable("SettlementAllocations");

            b.HasOne<SettlementPayment>().WithMany().HasForeignKey(x => x.SettlementPaymentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.SettlementPaymentId, x.ShipmentId }).IsUnique();
        });
        model.Entity<ParcelReturn>(b =>
        {
            b.ToTable("Returns");
            b.Property(x => x.Reason).IsRequired();
            b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);

        });
        model.Entity<Expense>(b =>
        {
            b.ToTable("Expenses");
            b.Property(x => x.Category).IsRequired();
            b.Property(x => x.Description).IsRequired();


        });
        model.Entity<AuditLog>(b =>
        {
            b.ToTable("AuditLogs");
            b.Property(x => x.Event).IsRequired();
            b.Property(x => x.EntityType).IsRequired();


        });
        model.Entity<SchemaVersion>(b =>
        {
            b.ToTable("SchemaVersions");


            b.HasIndex(x => x.Version).IsUnique();
        });
    }
}
