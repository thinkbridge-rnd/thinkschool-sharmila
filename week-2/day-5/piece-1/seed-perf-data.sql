-- Performance exercise: adds 50,000 test quotes across 500 authors to the LOCAL database.
-- Run it once in SSMS on the database from "dotnet user-secrets list".
-- Keep the data: the fix (next task) must be measured on the same data.
-- To remove the data later:
--   DELETE FROM Quotes WHERE Text LIKE N'Perf test quote %';

;WITH n AS (
    SELECT TOP (50000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i
    FROM sys.all_objects a CROSS JOIN sys.all_objects b
)
INSERT INTO Quotes (Author, Text, IsDeleted, CreatedAt, OwnerId)
SELECT CONCAT('Author ', i % 500),
       CONCAT('Perf test quote ', i),
       0,
       DATEADD(MINUTE, -i, SYSUTCDATETIME()),
       'local:1'
FROM n;

-- Check: should show about 50,000 quotes and about 500 authors (plus any quotes you had before).
SELECT COUNT(*) AS TotalQuotes, COUNT(DISTINCT Author) AS Authors FROM Quotes;
