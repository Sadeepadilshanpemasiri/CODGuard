CREATE TABLE CommercialSettings (
    Id INTEGER PRIMARY KEY CHECK(Id=1),
    Logo BLOB,
    ReceiptWidth INTEGER NOT NULL DEFAULT 80 CHECK(ReceiptWidth IN (58,80)),
    DateFormat TEXT NOT NULL DEFAULT 'yyyy-MM-dd',
    CurrencyFormat TEXT NOT NULL DEFAULT 'N2',
    DefaultCourierId INTEGER REFERENCES CourierCompanies(Id) ON DELETE SET NULL,
    BackupHours INTEGER NOT NULL DEFAULT 0 CHECK(BackupHours IN (0,24,168)),
    BackupKeep INTEGER NOT NULL DEFAULT 7 CHECK(BackupKeep BETWEEN 1 AND 50),
    IncludeReportLogo INTEGER NOT NULL DEFAULT 1 CHECK(IncludeReportLogo IN (0,1)),
    LockSalt BLOB, LockHash BLOB
);
INSERT INTO CommercialSettings(Id) VALUES(1);
