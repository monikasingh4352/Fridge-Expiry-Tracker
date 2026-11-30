-- Creates the Fridge Expiry Tracker tables if they do not exist yet.
-- Safe to run many times: existing tables and their data are never changed.
-- The database is shared with other apps: only the "fridge" schema and dbo.FridgeTracker_* tables are touched.

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'fridge') IS NULL
    EXEC(N'CREATE SCHEMA [fridge]');

-- Food items in the fridge.
IF OBJECT_ID(N'[fridge].[FoodItems]', N'U') IS NULL
    CREATE TABLE [fridge].[FoodItems] (
        [Id]         INT IDENTITY(1,1) NOT NULL,
        [Name]       NVARCHAR(100)     NOT NULL,
        [Quantity]   INT               NOT NULL,
        [Category]   NVARCHAR(MAX)     NOT NULL,
        [ExpiryDate] DATE              NOT NULL,
        [AddedOn]    DATE              NOT NULL,
        CONSTRAINT [PK_FoodItems] PRIMARY KEY ([Id])
    );

-- Accounts. Only a salted password hash is stored, never the password.
IF OBJECT_ID(N'[dbo].[FridgeTracker_Users]', N'U') IS NULL
    CREATE TABLE [dbo].[FridgeTracker_Users] (
        [Id]           INT IDENTITY(1,1) NOT NULL,
        [Name]         NVARCHAR(100)     NOT NULL,
        [Phone]        NVARCHAR(20)      NOT NULL,
        [Email]        NVARCHAR(256)     NOT NULL,
        [PasswordHash] NVARCHAR(MAX)     NOT NULL,
        [CreatedOn]    DATETIME2         NOT NULL,
        CONSTRAINT [PK_FridgeTracker_Users] PRIMARY KEY ([Id])
    );

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_FridgeTracker_Users_Email'
                 AND object_id = OBJECT_ID(N'[dbo].[FridgeTracker_Users]'))
    CREATE UNIQUE INDEX [IX_FridgeTracker_Users_Email] ON [dbo].[FridgeTracker_Users] ([Email]);

-- Product categories the user can pick from.
IF OBJECT_ID(N'[dbo].[FridgeTracker_Categories]', N'U') IS NULL
    CREATE TABLE [dbo].[FridgeTracker_Categories] (
        [Id]   INT IDENTITY(1,1) NOT NULL,
        [Name] NVARCHAR(50)      NOT NULL,
        CONSTRAINT [PK_FridgeTracker_Categories] PRIMARY KEY ([Id])
    );

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_FridgeTracker_Categories_Name'
                 AND object_id = OBJECT_ID(N'[dbo].[FridgeTracker_Categories]'))
    CREATE UNIQUE INDEX [IX_FridgeTracker_Categories_Name] ON [dbo].[FridgeTracker_Categories] ([Name]);

COMMIT TRANSACTION;
