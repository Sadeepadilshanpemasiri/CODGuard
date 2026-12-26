ALTER TABLE Customers ADD COLUMN NormalizedPhone TEXT NOT NULL DEFAULT '';
ALTER TABLE Customers ADD COLUMN AlternatePhone TEXT NOT NULL DEFAULT '';
ALTER TABLE Customers ADD COLUMN NormalizedAlternatePhone TEXT NOT NULL DEFAULT '';
ALTER TABLE Customers ADD COLUMN District TEXT NOT NULL DEFAULT '';
ALTER TABLE Customers ADD COLUMN City TEXT NOT NULL DEFAULT '';
ALTER TABLE Customers ADD COLUMN Notes TEXT NOT NULL DEFAULT '';
ALTER TABLE Products ADD COLUMN Category TEXT NOT NULL DEFAULT '';
ALTER TABLE Products ADD COLUMN Variant TEXT NOT NULL DEFAULT '';
ALTER TABLE Products ADD COLUMN Supplier TEXT NOT NULL DEFAULT '';
ALTER TABLE Products ADD COLUMN ReorderLevel INTEGER NOT NULL DEFAULT 0 CHECK(ReorderLevel>=0);
ALTER TABLE Products ADD COLUMN Active INTEGER NOT NULL DEFAULT 1;
ALTER TABLE Products ADD COLUMN Image BLOB;
ALTER TABLE InventoryTransactions ADD COLUMN StockDelta INTEGER NOT NULL DEFAULT 0;
ALTER TABLE InventoryTransactions ADD COLUMN ReservedDelta INTEGER NOT NULL DEFAULT 0;
ALTER TABLE InventoryTransactions ADD COLUMN OrderId INTEGER REFERENCES Orders(Id) ON DELETE RESTRICT;
ALTER TABLE InventoryTransactions ADD COLUMN ShipmentId INTEGER REFERENCES Shipments(Id) ON DELETE RESTRICT;
ALTER TABLE Orders ADD COLUMN OrderDate TEXT NOT NULL DEFAULT '2000-01-01 00:00:00';
ALTER TABLE Orders ADD COLUMN CustomerName TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN CustomerPhone TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN DeliveryAddress TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN District TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN City TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN Channel TEXT NOT NULL DEFAULT 'Other';
ALTER TABLE Orders ADD COLUMN PaymentMethod TEXT NOT NULL DEFAULT 'COD';
ALTER TABLE Orders ADD COLUMN DiscountMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(DiscountMinor)='integer' AND DiscountMinor>=0);
ALTER TABLE Orders ADD COLUMN DeliveryChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(DeliveryChargeMinor)='integer' AND DeliveryChargeMinor>=0);
ALTER TABLE Orders ADD COLUMN ActualCourierChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(ActualCourierChargeMinor)='integer' AND ActualCourierChargeMinor>=0);
ALTER TABLE Orders ADD COLUMN AdvanceMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(AdvanceMinor)='integer' AND AdvanceMinor>=0);
ALTER TABLE Orders ADD COLUMN Notes TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN ImportReference TEXT NOT NULL DEFAULT '';
ALTER TABLE Orders ADD COLUMN Managed INTEGER NOT NULL DEFAULT 0;
ALTER TABLE OrderItems ADD COLUMN ProductName TEXT NOT NULL DEFAULT '';
ALTER TABLE OrderItems ADD COLUMN Sku TEXT NOT NULL DEFAULT '';
ALTER TABLE OrderItems ADD COLUMN Variant TEXT NOT NULL DEFAULT '';
ALTER TABLE CourierCompanies ADD COLUMN DeliveryChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(DeliveryChargeMinor)='integer' AND DeliveryChargeMinor>=0);
ALTER TABLE CourierCompanies ADD COLUMN ReturnChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(ReturnChargeMinor)='integer' AND ReturnChargeMinor>=0);
ALTER TABLE CourierCompanies ADD COLUMN CodFeeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(CodFeeMinor)='integer' AND CodFeeMinor>=0);
ALTER TABLE CourierCompanies ADD COLUMN SettlementDays INTEGER NOT NULL DEFAULT 0 CHECK(SettlementDays>=0);
ALTER TABLE CourierCompanies ADD COLUMN Notes TEXT NOT NULL DEFAULT '';
ALTER TABLE Shipments ADD COLUMN SettlementStatus TEXT NOT NULL DEFAULT 'Not Due';
ALTER TABLE Shipments ADD COLUMN DeliveryChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(DeliveryChargeMinor)='integer' AND DeliveryChargeMinor>=0);
ALTER TABLE Shipments ADD COLUMN ReturnChargeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(ReturnChargeMinor)='integer' AND ReturnChargeMinor>=0);
ALTER TABLE Shipments ADD COLUMN CodFeeMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(CodFeeMinor)='integer' AND CodFeeMinor>=0);
ALTER TABLE Shipments ADD COLUMN DispatchedUtc TEXT;
ALTER TABLE Shipments ADD COLUMN DeliveredUtc TEXT;
ALTER TABLE Shipments ADD COLUMN ReturnedUtc TEXT;
ALTER TABLE Shipments ADD COLUMN SettlementDueUtc TEXT;
UPDATE Orders SET OrderDate = date(CreatedUtc), CustomerName = (SELECT Name FROM Customers WHERE Id=CustomerId),
 CustomerPhone = (SELECT Phone FROM Customers WHERE Id=CustomerId),
 DeliveryAddress = (SELECT Address FROM Customers WHERE Id=CustomerId);
UPDATE OrderItems SET ProductName = (SELECT Name FROM Products WHERE Id=ProductId), Sku = (SELECT Sku FROM Products WHERE Id=ProductId);
UPDATE InventoryTransactions SET StockDelta = Quantity;
UPDATE Shipments SET SettlementStatus = CASE WHEN Status='Delivered' AND CodAmountMinor>0 THEN 'Awaiting Settlement' ELSE 'Not Due' END;
CREATE INDEX IX_Customers_NormalizedPhone ON Customers(NormalizedPhone);
CREATE INDEX IX_Customers_NormalizedAlternatePhone ON Customers(NormalizedAlternatePhone);
CREATE UNIQUE INDEX UX_Orders_ImportReference ON Orders(ImportReference) WHERE ImportReference <> '';
CREATE INDEX IX_Orders_OrderDate ON Orders(OrderDate);
CREATE INDEX IX_InventoryTransactions_OrderId ON InventoryTransactions(OrderId);
CREATE TABLE StatusHistories (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, OrderId INTEGER NOT NULL REFERENCES Orders(Id) ON DELETE RESTRICT,
 ShipmentId INTEGER REFERENCES Shipments(Id) ON DELETE RESTRICT, Kind TEXT NOT NULL,
 Previous TEXT NOT NULL, Current TEXT NOT NULL, Note TEXT NOT NULL, CreatedUtc TEXT NOT NULL
);
CREATE INDEX IX_StatusHistories_OrderId ON StatusHistories(OrderId);
CREATE TABLE ShipmentLines (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT,
 OrderItemId INTEGER NOT NULL REFERENCES OrderItems(Id) ON DELETE RESTRICT, Quantity INTEGER NOT NULL CHECK(Quantity>0),
 UNIQUE(ShipmentId,OrderItemId)
);
CREATE TRIGGER ProtectSettlementPaymentsUpdate BEFORE UPDATE ON SettlementPayments BEGIN SELECT RAISE(ABORT,'Settlement history is immutable'); END;
CREATE TRIGGER ProtectSettlementPaymentsDelete BEFORE DELETE ON SettlementPayments BEGIN SELECT RAISE(ABORT,'Settlement history is immutable'); END;
CREATE TRIGGER ProtectSettlementAllocationsUpdate BEFORE UPDATE ON SettlementAllocations BEGIN SELECT RAISE(ABORT,'Settlement allocations are immutable'); END;
CREATE TRIGGER ProtectSettlementAllocationsDelete BEFORE DELETE ON SettlementAllocations BEGIN SELECT RAISE(ABORT,'Settlement allocations are immutable'); END;

