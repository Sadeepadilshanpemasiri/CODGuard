using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CODGuard.Tests;

public sealed class FoundationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "CODGuardTests", Guid.NewGuid().ToString("N"));
    private BusinessSettings Settings => new("Test Shop", "Owner", "0710000000", "", "en", "Light", Path.Combine(root, "backup"));

    [Fact]
    public void MoneyIsExact()
    {
        Assert.Equal(299099L, Money.ToMinorUnits(2990.99m));
        Assert.Equal(2990.99m, Money.FromMinorUnits(299099));
        Assert.Throws<ArgumentException>(() => Money.ToMinorUnits(0.001m));
        Assert.Throws<OverflowException>(() => Money.ToMinorUnits(decimal.MaxValue));
    }

    [Fact]
    public void InitializationIsIdempotentAndEmpty()
    {
        var workspace = new LocalWorkspace(root);
        Database.Initialize(workspace.DataPath);
        Assert.Null(workspace.Load());
        Assert.Equal(new DashboardSummary(0, 0, 0, 0), workspace.Summary());
        using var db = Database.Open(workspace.DataPath);
        Assert.Equal(Enumerable.Range(1, Database.CurrentVersion).ToArray(), db.SchemaVersions.OrderBy(x => x.Version).Select(x => x.Version).ToArray());
    }

    [Fact]
    public void SettingsSurviveReopening()
    {
        var workspace = new LocalWorkspace(root);
        workspace.Setup(Settings, "Courier One", false);
        workspace.Save(Settings with { Theme = "Dark", Language = "ta", Name = "Updated" });
        var reopened = new LocalWorkspace(root);
        Assert.Equal(Settings with { Theme = "Dark", Language = "ta", Name = "Updated" }, reopened.Load());
        Assert.Equal(1, reopened.Summary().Couriers);
    }

    [Fact]
    public void DemoIsIsolatedAndExitPersists()
    {
        var workspace = new LocalWorkspace(root);
        workspace.Setup(Settings, "", true);
        Assert.True(new LocalWorkspace(root).IsDemo);
        Assert.Equal(1, workspace.Summary().Orders);
        workspace.ExitDemo();
        var real = new LocalWorkspace(root);
        Assert.False(real.IsDemo);
        Assert.Null(real.Load());
        Assert.Equal(new DashboardSummary(0, 0, 0, 0), real.Summary());
        real.Setup(Settings with { Name = "Second demo" }, "", true);
        Assert.Equal("Second demo", real.Load()?.Name);
        Assert.Equal(1, real.Summary().Orders);
    }

    [Fact]
    public void SetupRejectsInvalidProfileWithoutWriting()
    {
        var workspace = new LocalWorkspace(root);
        Assert.Throws<ValidationException>(() => workspace.Setup(Settings with { Name = " " }, "", false));
        Assert.Null(workspace.Load());
    }

    [Fact]
    public void ForeignKeysAreEnforced()
    {
        var workspace = new LocalWorkspace(root);
        using var db = Database.Open(workspace.DataPath);
        db.Orders.Add(new Order { CustomerId = 999, OrderNumber = "invalid", Status = "New" });
        Assert.Throws<Microsoft.EntityFrameworkCore.DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void MultipleShipmentsAndSettlementsCanBeStoredExactly()
    {
        var workspace = new LocalWorkspace(root);
        workspace.Setup(Settings, "", true);
        using var db = Database.Open(workspace.DataPath);
        var shipment = db.Shipments.Single();
        db.Shipments.Add(new Shipment
        {
            OrderId = shipment.OrderId, CourierCompanyId = shipment.CourierCompanyId,
            TrackingNumber = "second", Status = "Dispatched", CodAmountMinor = 12345
        });
        var first = new SettlementPayment { CourierCompanyId = shipment.CourierCompanyId, Reference = "A", AmountMinor = 10001 };
        var second = new SettlementPayment { CourierCompanyId = shipment.CourierCompanyId, Reference = "B", AmountMinor = 23002 };
        db.SettlementPayments.AddRange(first, second);
        db.SaveChanges();
        db.SettlementAllocations.AddRange(
            new SettlementAllocation { ShipmentId = shipment.Id, SettlementPaymentId = first.Id, AmountMinor = first.AmountMinor },
            new SettlementAllocation { ShipmentId = shipment.Id, SettlementPaymentId = second.Id, AmountMinor = second.AmountMinor });
        db.SaveChanges();
        Assert.Equal(2, db.Shipments.Count());
        Assert.Equal(33003L, db.SettlementAllocations.Sum(x => x.AmountMinor));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
