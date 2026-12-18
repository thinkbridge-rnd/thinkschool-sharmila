-- The per-author query that EF Core sends about 500 times for one request.
-- Use it to get the execution plan in SSMS:
--   1. Press Ctrl+M (Include Actual Execution Plan).
--   2. Press F5.
--   3. Look at the "Execution plan" tab and the "Messages" tab (logical reads).
-- If the column list in your EF log is different, use the one from the log.

SET STATISTICS IO, TIME ON;

SELECT [q].[Id], [q].[Author], [q].[CreatedAt], [q].[IsDeleted], [q].[OwnerId], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit) AND [q].[Author] = N'Author 7'
ORDER BY [q].[CreatedAt] DESC;

SET STATISTICS IO, TIME OFF;
