-- Inserts the starting list of categories. Only categories that are missing are added,
-- so this is safe to run many times and never removes or renames a category.
-- To add a category later, add a row here (or insert it straight into the table).

SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO [dbo].[FridgeTracker_Categories] ([Name])
SELECT v.[Name]
FROM (VALUES
    (1, N'Dairy'),
    (2, N'Vegetables'),
    (3, N'Fruit'),
    (4, N'Meat & Fish'),
    (5, N'Bakery'),
    (6, N'Drinks'),
    (7, N'Leftovers'),
    (8, N'Other')
) AS v([SortOrder], [Name])
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[FridgeTracker_Categories] c WHERE c.[Name] = v.[Name])
ORDER BY v.[SortOrder];

COMMIT TRANSACTION;
