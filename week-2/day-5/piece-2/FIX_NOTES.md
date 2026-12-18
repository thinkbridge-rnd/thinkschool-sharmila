
## Changes I made

1. Removed the N+1 (AuthorEndpointsExtensions.cs): the foreach loop that ran one query per author is replaced by
   one GroupBy projection. SQL Server now groups, counts and finds the latest quote in ONE query.
   I used a projection, not Include, because Author is a column, not a related table,
   and a projection reads only the columns the response needs.
   The route changed from /api/authors/summary-slow to /api/authors/summary.
2. Author was nvarchar(max). SQL Server cannot use nvarchar(max) as an index key
   (this is also why SSMS showed no Missing Index hint before). Changed it to nvarchar(200),
   because Quote.Create already limits Author to 200 characters.
3. Added the index IX_Quotes_Author_CreatedAt on (Author, CreatedAt), filtered to IsDeleted = 0,
   with INCLUDE (Text). Migration: AddAuthorIndexToQuotes.
4. The two integration tests now call /api/authors/summary and still pass.

## The SQL now (one query, from the API log)

```sql
SELECT [q].[Author], COUNT(*), (
    SELECT TOP(1) [q0].[Text]
    FROM [Quotes] AS [q0]
    WHERE [q0].[IsDeleted] = CAST(0 AS bit) AND [q].[Author] = [q0].[Author]
    ORDER BY [q0].[CreatedAt] DESC), MAX([q].[CreatedAt])
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit)
GROUP BY [q].[Author]
```

## Before / after execution plans

### Before (one of the 516 per-author queries)
![before plan](../piece-1/screenshots/baseline-plan.png)

- Clustered Index Scan on PK_Quotes (92% of cost): reads about 50,000 rows
- Filter keeps 100 rows for one author, then Sort by CreatedAt
- 747 logical reads per query, run 516 times per request = about 385,000 logical reads per request

### After (the one query)
![after plan](screenshots/after-plan.png)

Read from right to left:
- Index Scan on IX_Quotes_Author_CreatedAt (78%): reads the rows once, already sorted by Author
- Stream Aggregate (5%): counts and finds MAX(CreatedAt) per author, no Sort needed because the index is in order
- Index Seek on IX_Quotes_Author_CreatedAt (17%) + Top: for each author, jumps straight to the newest quote
  and reads Text from the index (INCLUDE), so no Key Lookup
- No Clustered Index Scan on PK_Quotes and no Sort
- Messages tab: 2,207 logical reads in total, CPU 55 ms, elapsed 57 ms (before: about 385,000 logical reads per request)
