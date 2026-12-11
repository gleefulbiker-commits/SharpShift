use sharpshift;

CREATE TABLE dbo.Contractor
(
    ContractorId NVARCHAR(100) NOT NULL,
    CompanyName  NVARCHAR(200) NOT NULL,
    ContactName  NVARCHAR(200) NULL,
    Email        NVARCHAR(320) NULL,
    Phone        NVARCHAR(50) NULL,
    CreatedAtUtc DATETIMEOFFSET(7) NOT NULL
        CONSTRAINT DF_Contractor_CreatedAtUtc
        DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),

    CONSTRAINT PK_Contractor PRIMARY KEY (ContractorId)
);

CREATE TABLE dbo.Customer
(
    CustomerId   NVARCHAR(100) NOT NULL,
    CompanyName  NVARCHAR(200) NOT NULL,
    ContactName  NVARCHAR(200) NULL,
    Email        NVARCHAR(320) NULL,
    Phone        NVARCHAR(50) NULL,
    CreatedAtUtc DATETIMEOFFSET(7) NOT NULL
        CONSTRAINT DF_Customer_CreatedAtUtc
        DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),

    CONSTRAINT PK_Customer PRIMARY KEY (CustomerId)
);

CREATE TABLE dbo.License
(
    LicenseId    NVARCHAR(100) NOT NULL,
    CustomerId   NVARCHAR(100) NOT NULL,
    ContractorId NVARCHAR(100) NULL,
    IssuedAtUtc  DATETIMEOFFSET(7) NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET(7) NOT NULL,
    ScopesJson   NVARCHAR(MAX) NOT NULL,
    Signature    VARCHAR(128) NOT NULL,

    CONSTRAINT PK_License PRIMARY KEY (LicenseId),
    CONSTRAINT FK_License_Customer
        FOREIGN KEY (CustomerId) REFERENCES dbo.Customer (CustomerId)
        ON DELETE NO ACTION,
    CONSTRAINT FK_License_Contractor
        FOREIGN KEY (ContractorId) REFERENCES dbo.Contractor (ContractorId)
        ON DELETE NO ACTION,
    CONSTRAINT CK_License_ExpiryAfterIssued
        CHECK (ExpiresAtUtc > IssuedAtUtc)
);

CREATE INDEX IX_License_CustomerId ON dbo.License (CustomerId);
CREATE INDEX IX_License_ContractorId ON dbo.License (ContractorId);