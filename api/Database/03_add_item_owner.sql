-- Gives every food item an owner, so each user only sees their own items.
-- Safe to run many times: only adds what is missing, never changes or deletes data.
-- Items added before this script have no owner (UserId is NULL) and are shown to nobody.

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'[fridge].[FoodItems]', N'UserId') IS NULL
    ALTER TABLE [fridge].[FoodItems] ADD [UserId] INT NULL;

-- EXEC so these run after the column above exists.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_FoodItems_UserId'
                 AND object_id = OBJECT_ID(N'[fridge].[FoodItems]'))
    EXEC(N'CREATE INDEX [IX_FoodItems_UserId] ON [fridge].[FoodItems] ([UserId])');

IF OBJECT_ID(N'[fridge].[FK_FoodItems_FridgeTracker_Users]', N'F') IS NULL
    EXEC(N'ALTER TABLE [fridge].[FoodItems] ADD CONSTRAINT [FK_FoodItems_FridgeTracker_Users]
           FOREIGN KEY ([UserId]) REFERENCES [dbo].[FridgeTracker_Users] ([Id])');

COMMIT TRANSACTION;
