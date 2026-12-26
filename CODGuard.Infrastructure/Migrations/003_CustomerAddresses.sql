CREATE TABLE CustomerAddresses (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CustomerId INTEGER NOT NULL REFERENCES Customers(Id) ON DELETE RESTRICT,
    Label TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Label)) > 0),
    Address TEXT NOT NULL CHECK(length(trim(Address)) > 0),
    District TEXT NOT NULL CHECK(length(trim(District)) > 0),
    City TEXT NOT NULL CHECK(length(trim(City)) > 0),
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NOT NULL,
    UNIQUE(CustomerId, Label)
);
