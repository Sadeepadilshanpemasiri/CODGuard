CREATE INDEX IX_Orders_Status_Date ON Orders(Status,OrderDate);
CREATE INDEX IX_Shipments_Status_Delivered ON Shipments(Status,DeliveredUtc);
CREATE INDEX IX_Shipments_DispatchedUtc ON Shipments(DispatchedUtc);
CREATE INDEX IX_InventoryTransactions_Shipment_Reason ON InventoryTransactions(ShipmentId,Reason);
CREATE INDEX IX_StatementRecords_Batch_State_Row ON StatementRecords(StatementBatchId,State,SourceRow);
CREATE INDEX IX_BankReceipts_Date ON BankReceipts(ReceiptDate);
