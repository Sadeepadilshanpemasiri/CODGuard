CREATE TABLE BusinessProfiles (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Name TEXT NOT NULL CHECK(length(trim(Name)) BETWEEN 1 AND 200),
    OwnerName TEXT NOT NULL CHECK(length(trim(OwnerName)) BETWEEN 1 AND 200),
    Phone TEXT NOT NULL,
    Email TEXT NOT NULL
);

CREATE TABLE Users (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    DisplayName TEXT NOT NULL,
    BusinessProfileId INTEGER NOT NULL REFERENCES BusinessProfiles(Id) ON DELETE RESTRICT
);
CREATE INDEX IX_Users_BusinessProfileId ON Users(BusinessProfileId);

CREATE TABLE Settings (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    BusinessProfileId INTEGER NOT NULL REFERENCES BusinessProfiles(Id) ON DELETE RESTRICT,
    Language TEXT NOT NULL CHECK(Language IN ('en','si','ta')),
    Theme TEXT NOT NULL CHECK(Theme IN ('Light','Dark')),
    Currency TEXT NOT NULL CHECK(Currency = 'LKR'),
    TimeZone TEXT NOT NULL CHECK(TimeZone = 'Asia/Colombo'),
    BackupPath TEXT NOT NULL CHECK(length(trim(BackupPath)) > 0)
);
CREATE UNIQUE INDEX UX_Settings_BusinessProfileId ON Settings(BusinessProfileId);

CREATE TABLE Customers (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Name TEXT NOT NULL,
    Phone TEXT NOT NULL,
    Address TEXT NOT NULL
);

CREATE TABLE Products (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Sku TEXT NOT NULL,
    Name TEXT NOT NULL,
    UnitCostMinor INTEGER NOT NULL CHECK(typeof(UnitCostMinor) = 'integer' AND UnitCostMinor >= 0),
    UnitPriceMinor INTEGER NOT NULL CHECK(typeof(UnitPriceMinor) = 'integer' AND UnitPriceMinor >= 0)
);
CREATE UNIQUE INDEX UX_Products_Sku ON Products(Sku);

CREATE TABLE InventoryTransactions (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    ProductId INTEGER NOT NULL REFERENCES Products(Id) ON DELETE RESTRICT,
    Quantity INTEGER NOT NULL CHECK(typeof(Quantity) = 'integer' AND Quantity <> 0),
    Reason TEXT NOT NULL
);
CREATE INDEX IX_InventoryTransactions_ProductId ON InventoryTransactions(ProductId);

CREATE TABLE Orders (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    CustomerId INTEGER NOT NULL REFERENCES Customers(Id) ON DELETE RESTRICT,
    OrderNumber TEXT NOT NULL,
    Status TEXT NOT NULL
);
CREATE UNIQUE INDEX UX_Orders_OrderNumber ON Orders(OrderNumber);
CREATE INDEX IX_Orders_CustomerId ON Orders(CustomerId);

CREATE TABLE OrderItems (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    OrderId INTEGER NOT NULL REFERENCES Orders(Id) ON DELETE RESTRICT,
    ProductId INTEGER NOT NULL REFERENCES Products(Id) ON DELETE RESTRICT,
    Quantity INTEGER NOT NULL CHECK(typeof(Quantity) = 'integer' AND Quantity > 0),
    UnitPriceMinor INTEGER NOT NULL CHECK(typeof(UnitPriceMinor) = 'integer' AND UnitPriceMinor >= 0),
    UnitCostMinor INTEGER NOT NULL CHECK(typeof(UnitCostMinor) = 'integer' AND UnitCostMinor >= 0)
);
CREATE INDEX IX_OrderItems_OrderId ON OrderItems(OrderId);
CREATE INDEX IX_OrderItems_ProductId ON OrderItems(ProductId);

CREATE TABLE CourierCompanies (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Name TEXT NOT NULL,
    Contact TEXT NOT NULL
);
CREATE UNIQUE INDEX UX_CourierCompanies_Name ON CourierCompanies(Name);

CREATE TABLE CourierRateRules (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
    Region TEXT NOT NULL,
    FeeMinor INTEGER NOT NULL CHECK(typeof(FeeMinor) = 'integer' AND FeeMinor >= 0)
);
CREATE INDEX IX_CourierRateRules_CourierCompanyId ON CourierRateRules(CourierCompanyId);

CREATE TABLE Shipments (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    OrderId INTEGER NOT NULL REFERENCES Orders(Id) ON DELETE RESTRICT,
    CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
    TrackingNumber TEXT NOT NULL,
    Status TEXT NOT NULL,
    CodAmountMinor INTEGER NOT NULL CHECK(typeof(CodAmountMinor) = 'integer' AND CodAmountMinor >= 0)
);
CREATE UNIQUE INDEX UX_Shipments_CourierCompanyId_TrackingNumber ON Shipments(CourierCompanyId,TrackingNumber);
CREATE INDEX IX_Shipments_OrderId ON Shipments(OrderId);

CREATE TABLE ReconciliationBatches (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
    Reference TEXT NOT NULL
);
CREATE UNIQUE INDEX UX_ReconciliationBatches_CourierCompanyId_Reference ON ReconciliationBatches(CourierCompanyId,Reference);

CREATE TABLE ReconciliationRecords (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    ReconciliationBatchId INTEGER NOT NULL REFERENCES ReconciliationBatches(Id) ON DELETE RESTRICT,
    ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT,
    ReportedCodMinor INTEGER NOT NULL CHECK(typeof(ReportedCodMinor) = 'integer' AND ReportedCodMinor >= 0),
    ReportedFeeMinor INTEGER NOT NULL CHECK(typeof(ReportedFeeMinor) = 'integer' AND ReportedFeeMinor >= 0)
);
CREATE UNIQUE INDEX UX_ReconciliationRecords_ReconciliationBatchId_ShipmentId ON ReconciliationRecords(ReconciliationBatchId,ShipmentId);
CREATE INDEX IX_ReconciliationRecords_ShipmentId ON ReconciliationRecords(ShipmentId);

CREATE TABLE SettlementPayments (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
    Reference TEXT NOT NULL,
    AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor) = 'integer' AND AmountMinor >= 0)
);
CREATE UNIQUE INDEX UX_SettlementPayments_CourierCompanyId_Reference ON SettlementPayments(CourierCompanyId,Reference);

CREATE TABLE SettlementAllocations (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    SettlementPaymentId INTEGER NOT NULL REFERENCES SettlementPayments(Id) ON DELETE RESTRICT,
    ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT,
    AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor) = 'integer' AND AmountMinor >= 0)
);
CREATE UNIQUE INDEX UX_SettlementAllocations_SettlementPaymentId_ShipmentId ON SettlementAllocations(SettlementPaymentId,ShipmentId);
CREATE INDEX IX_SettlementAllocations_ShipmentId ON SettlementAllocations(ShipmentId);

CREATE TABLE Returns (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT,
    Reason TEXT NOT NULL,
    ReturnFeeMinor INTEGER NOT NULL CHECK(typeof(ReturnFeeMinor) = 'integer' AND ReturnFeeMinor >= 0)
);
CREATE INDEX IX_Returns_ShipmentId ON Returns(ShipmentId);

CREATE TABLE Expenses (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Category TEXT NOT NULL,
    Description TEXT NOT NULL,
    AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor) = 'integer' AND AmountMinor >= 0)
);

CREATE TABLE AuditLogs (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Event TEXT NOT NULL,
    EntityType TEXT NOT NULL,
    EntityId INTEGER NOT NULL
);

CREATE TABLE SchemaVersions (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    Version INTEGER NOT NULL CHECK(Version > 0)
);
CREATE UNIQUE INDEX UX_SchemaVersions_Version ON SchemaVersions(Version);
