ALTER TABLE CourierCompanies ADD COLUMN DeductDeliveryFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductDeliveryFee IN (0,1));
ALTER TABLE CourierCompanies ADD COLUMN DeductReturnFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductReturnFee IN (0,1));
ALTER TABLE CourierCompanies ADD COLUMN DeductCodFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductCodFee IN (0,1));
ALTER TABLE CourierCompanies ADD COLUMN SettlementToleranceMinor INTEGER NOT NULL DEFAULT 0 CHECK(typeof(SettlementToleranceMinor)='integer' AND SettlementToleranceMinor>=0);
ALTER TABLE Shipments ADD COLUMN DeductDeliveryFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductDeliveryFee IN (0,1));
ALTER TABLE Shipments ADD COLUMN DeductReturnFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductReturnFee IN (0,1));
ALTER TABLE Shipments ADD COLUMN DeductCodFee INTEGER NOT NULL DEFAULT 1 CHECK(DeductCodFee IN (0,1));

CREATE TABLE StatementMappings (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
 Name TEXT NOT NULL COLLATE NOCASE, StatementType TEXT NOT NULL, ColumnsJson TEXT NOT NULL, UpdatedUtc TEXT NOT NULL,
 UNIQUE(CourierCompanyId, Name, StatementType)
);
CREATE TABLE StatementBatches (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
 StatementType TEXT NOT NULL, FileName TEXT NOT NULL, Fingerprint TEXT NOT NULL UNIQUE,
 FileBytes INTEGER NOT NULL CHECK(FileBytes>=0), HeadersJson TEXT NOT NULL, MappingJson TEXT NOT NULL, ImportedUtc TEXT NOT NULL
);
CREATE INDEX IX_StatementBatches_Courier ON StatementBatches(CourierCompanyId);
CREATE TABLE StatementRecords (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, StatementBatchId INTEGER NOT NULL REFERENCES StatementBatches(Id) ON DELETE RESTRICT,
 CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT, StatementType TEXT NOT NULL,
 SourceRow INTEGER NOT NULL CHECK(SourceRow>0), SourceJson TEXT NOT NULL,
 Tracking TEXT NOT NULL, Waybill TEXT NOT NULL, ExternalReference TEXT NOT NULL, DeliveryDate TEXT,
 DeliveryStatus TEXT NOT NULL,
 CodMinor INTEGER CHECK(CodMinor IS NULL OR (typeof(CodMinor)='integer' AND CodMinor>=0)),
 DeliveryFeeMinor INTEGER CHECK(DeliveryFeeMinor IS NULL OR (typeof(DeliveryFeeMinor)='integer' AND DeliveryFeeMinor>=0)),
 ReturnFeeMinor INTEGER CHECK(ReturnFeeMinor IS NULL OR (typeof(ReturnFeeMinor)='integer' AND ReturnFeeMinor>=0)),
 CodFeeMinor INTEGER CHECK(CodFeeMinor IS NULL OR (typeof(CodFeeMinor)='integer' AND CodFeeMinor>=0)),
 OtherDeductionMinor INTEGER CHECK(OtherDeductionMinor IS NULL OR (typeof(OtherDeductionMinor)='integer' AND OtherDeductionMinor>=0)),
 NetMinor INTEGER CHECK(NetMinor IS NULL OR typeof(NetMinor)='integer'),
 SettlementDate TEXT, TransactionReference TEXT NOT NULL, NormalizedTransactionReference TEXT NOT NULL,
 Fingerprint TEXT NOT NULL, PaymentKey TEXT NOT NULL,
 MatchKind TEXT NOT NULL, MatchReason TEXT NOT NULL, ProposedShipmentId INTEGER REFERENCES Shipments(Id) ON DELETE RESTRICT,
 CandidateIds TEXT NOT NULL, ValidationError TEXT NOT NULL, RequiresReview INTEGER NOT NULL CHECK(RequiresReview IN (0,1)), State TEXT NOT NULL CHECK(State IN ('Pending','Approved','Rejected','Reversed','Duplicate','Invalid')),
 MatchedShipmentId INTEGER REFERENCES Shipments(Id) ON DELETE RESTRICT,
 CHECK(State<>'Approved' OR MatchedShipmentId IS NOT NULL), UNIQUE(StatementBatchId,SourceRow)
);
CREATE INDEX IX_StatementRecords_CourierFingerprint ON StatementRecords(CourierCompanyId,Fingerprint);
CREATE INDEX IX_StatementRecords_PaymentKey ON StatementRecords(CourierCompanyId,PaymentKey);
CREATE INDEX IX_StatementRecords_Matched ON StatementRecords(MatchedShipmentId,State);
CREATE UNIQUE INDEX UX_StatementRecords_ApprovedPayment ON StatementRecords(CourierCompanyId,StatementType,NormalizedTransactionReference,MatchedShipmentId)
 WHERE State='Approved' AND StatementType IN ('Remittance','Adjustment') AND NormalizedTransactionReference<>'';
CREATE TABLE StatementDecisions (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, StatementRecordId INTEGER NOT NULL REFERENCES StatementRecords(Id) ON DELETE RESTRICT,
 ShipmentId INTEGER REFERENCES Shipments(Id) ON DELETE RESTRICT, PreviousState TEXT NOT NULL, State TEXT NOT NULL,
 Reason TEXT NOT NULL CHECK(length(trim(Reason))>0), CreatedUtc TEXT NOT NULL
);
CREATE INDEX IX_StatementDecisions_Record ON StatementDecisions(StatementRecordId);
CREATE TABLE BankReceipts (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, CourierCompanyId INTEGER NOT NULL REFERENCES CourierCompanies(Id) ON DELETE RESTRICT,
 Reference TEXT NOT NULL, NormalizedReference TEXT NOT NULL, ReceiptDate TEXT NOT NULL, AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor)='integer' AND AmountMinor>0),
 EvidenceNote TEXT NOT NULL CHECK(length(trim(EvidenceNote))>0), ConfirmedUtc TEXT NOT NULL
);
CREATE INDEX IX_BankReceipts_Reference ON BankReceipts(NormalizedReference);
CREATE TABLE BankAllocations (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, BankReceiptId INTEGER NOT NULL REFERENCES BankReceipts(Id) ON DELETE RESTRICT,
 ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT, AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor)='integer' AND AmountMinor>0),
 Reason TEXT NOT NULL CHECK(length(trim(Reason))>0), CreatedUtc TEXT NOT NULL
);
CREATE INDEX IX_BankAllocations_Receipt ON BankAllocations(BankReceiptId);
CREATE INDEX IX_BankAllocations_Shipment ON BankAllocations(ShipmentId);
CREATE TABLE BankReceiptReversals (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, BankReceiptId INTEGER NOT NULL UNIQUE REFERENCES BankReceipts(Id) ON DELETE RESTRICT,
 Reason TEXT NOT NULL CHECK(length(trim(Reason))>0), CreatedUtc TEXT NOT NULL
);
CREATE TABLE BankAllocationReversals (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, BankAllocationId INTEGER NOT NULL UNIQUE REFERENCES BankAllocations(Id) ON DELETE RESTRICT,
 Reason TEXT NOT NULL CHECK(length(trim(Reason))>0), CreatedUtc TEXT NOT NULL
);
CREATE TABLE ExpectedAdjustments (
 Id INTEGER PRIMARY KEY AUTOINCREMENT, ShipmentId INTEGER NOT NULL REFERENCES Shipments(Id) ON DELETE RESTRICT,
 AmountMinor INTEGER NOT NULL CHECK(typeof(AmountMinor)='integer' AND AmountMinor<>0),
 ReversesId INTEGER UNIQUE REFERENCES ExpectedAdjustments(Id) ON DELETE RESTRICT,
 Reason TEXT NOT NULL CHECK(length(trim(Reason))>0), CreatedUtc TEXT NOT NULL
);
CREATE INDEX IX_ExpectedAdjustments_Shipment ON ExpectedAdjustments(ShipmentId);
CREATE TRIGGER ProtectStatementSourceUpdate BEFORE UPDATE OF StatementBatchId,CourierCompanyId,StatementType,SourceRow,SourceJson,Tracking,Waybill,ExternalReference,DeliveryDate,DeliveryStatus,CodMinor,DeliveryFeeMinor,ReturnFeeMinor,CodFeeMinor,OtherDeductionMinor,NetMinor,SettlementDate,TransactionReference,NormalizedTransactionReference,Fingerprint,PaymentKey,MatchKind,MatchReason,ProposedShipmentId,CandidateIds,ValidationError,RequiresReview ON StatementRecords
 BEGIN SELECT RAISE(ABORT,'Statement source is immutable'); END;
CREATE TRIGGER ProtectStatementRecordDelete BEFORE DELETE ON StatementRecords BEGIN SELECT RAISE(ABORT,'Statement source is immutable'); END;
CREATE TRIGGER ValidateBankAllocation BEFORE INSERT ON BankAllocations BEGIN
 SELECT CASE WHEN EXISTS(SELECT 1 FROM BankReceiptReversals WHERE BankReceiptId=NEW.BankReceiptId) THEN RAISE(ABORT,'Bank receipt is reversed') END;
 SELECT CASE WHEN (SELECT CourierCompanyId FROM BankReceipts WHERE Id=NEW.BankReceiptId)<>(SELECT CourierCompanyId FROM Shipments WHERE Id=NEW.ShipmentId) THEN RAISE(ABORT,'Courier mismatch') END;
 SELECT CASE WHEN NEW.AmountMinor+coalesce((SELECT sum(a.AmountMinor) FROM BankAllocations a WHERE a.BankReceiptId=NEW.BankReceiptId AND NOT EXISTS(SELECT 1 FROM BankAllocationReversals r WHERE r.BankAllocationId=a.Id)),0)>(SELECT AmountMinor FROM BankReceipts WHERE Id=NEW.BankReceiptId) THEN RAISE(ABORT,'Receipt allocation exceeds available receipt') END;
END;
CREATE TRIGGER ValidateBankReceiptReference BEFORE INSERT ON BankReceipts BEGIN
 SELECT CASE WHEN EXISTS(SELECT 1 FROM BankReceipts r WHERE r.NormalizedReference=NEW.NormalizedReference
 AND NOT EXISTS(SELECT 1 FROM BankReceiptReversals v WHERE v.BankReceiptId=r.Id)) THEN RAISE(ABORT,'Active bank receipt reference already exists') END;
END;
CREATE TRIGGER ValidateReceiptReversal BEFORE INSERT ON BankReceiptReversals BEGIN
 SELECT CASE WHEN EXISTS(SELECT 1 FROM BankAllocations a WHERE a.BankReceiptId=NEW.BankReceiptId AND NOT EXISTS(SELECT 1 FROM BankAllocationReversals r WHERE r.BankAllocationId=a.Id)) THEN RAISE(ABORT,'Reverse allocations before receipt') END;
END;
CREATE TRIGGER ProtectStatementBatchesUpdate BEFORE UPDATE ON StatementBatches BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectStatementBatchesDelete BEFORE DELETE ON StatementBatches BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectStatementDecisionsUpdate BEFORE UPDATE ON StatementDecisions BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectStatementDecisionsDelete BEFORE DELETE ON StatementDecisions BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankReceiptsUpdate BEFORE UPDATE ON BankReceipts BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankReceiptsDelete BEFORE DELETE ON BankReceipts BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankAllocationsUpdate BEFORE UPDATE ON BankAllocations BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankAllocationsDelete BEFORE DELETE ON BankAllocations BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankReceiptReversalsUpdate BEFORE UPDATE ON BankReceiptReversals BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankReceiptReversalsDelete BEFORE DELETE ON BankReceiptReversals BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankAllocationReversalsUpdate BEFORE UPDATE ON BankAllocationReversals BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectBankAllocationReversalsDelete BEFORE DELETE ON BankAllocationReversals BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectExpectedAdjustmentsUpdate BEFORE UPDATE ON ExpectedAdjustments BEGIN SELECT RAISE(ABORT,'History is immutable'); END;
CREATE TRIGGER ProtectExpectedAdjustmentsDelete BEFORE DELETE ON ExpectedAdjustments BEGIN SELECT RAISE(ABORT,'History is immutable'); END;

