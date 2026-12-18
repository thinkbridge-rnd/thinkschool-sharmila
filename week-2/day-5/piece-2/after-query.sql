-- The ONE query that EF Core now sends for GET /api/authors/summary (copied from the API log).
-- Use it to get the AFTER execution plan in SSMS:
--   1. Press Ctrl+M (Include Actual Execution Plan).
--   2. Press F5.
--   3. Look at the "Execution plan" tab and the "Messages" tab (logical reads).

SET STATISTICS IO, TIME ON;

SELECT [q].[Author], COUNT(*), (
    SELECT TOP(1) [q0].[Text]
    FROM [Quotes] AS [q0]
    WHERE [q0].[IsDeleted] = CAST(0 AS bit) AND [q].[Author] = [q0].[Author]
    ORDER BY [q0].[CreatedAt] DESC), MAX([q].[CreatedAt])
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit)
GROUP BY [q].[Author];

SET STATISTICS IO, TIME OFF;
