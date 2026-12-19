
## Which query and why
The quote list (GET /api/quotes) is the hottest read path: it is open to everyone and is the
first call any screen makes. Both versions return the same read model (QuoteListItem) and the same JSON.

- EF Core version: `QuotesApi/Features/Quotes/Queries/GetQuotesQuery.cs`
- Dapper version: `QuotesApi/Features/Quotes/Queries/GetQuotesWithDapperQuery.cs`


## SQL

### EF Core (copied from the EF SQL log)
```sql
-- Command 1: the count
SELECT COUNT(*)
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit)

-- Command 2: the page
SELECT [q].[Id], [q].[Author], [q].[Text], [q].[CreatedAt], (
    SELECT COUNT(*)
    FROM [Collections] AS [c]
    WHERE EXISTS (
        SELECT 1
        FROM [CollectionItem] AS [c0]
        WHERE [c].[Id] = [c0].[CollectionId] AND [c0].[QuoteId] = [q].[Id]))
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit)
ORDER BY [q].[Id]
OFFSET @p ROWS FETCH NEXT @p1 ROWS ONLY
```

### Dapper (written by hand)
```sql
SELECT COUNT(*)
FROM Quotes
WHERE IsDeleted = 0;

SELECT q.Id,
       q.Author,
       q.Text,
       q.CreatedAt,
       (SELECT COUNT(*) FROM CollectionItem i WHERE i.QuoteId = q.Id) AS SavedInCollections
FROM Quotes q
WHERE q.IsDeleted = 0
ORDER BY q.Id
OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
```

### Differences
- EF Core sends 2 commands (count, then page). Dapper sends both SELECTs in 1 command (1 round trip).
- EF Core counts collections by reading the Collections table plus an EXISTS on CollectionItem
  (two tables, because my LINQ said "collections that contain this quote"). The hand-written SQL counts
  CollectionItem rows directly, because the unique index on (CollectionId, QuoteId) already
  allows a quote only once per collection.
- EF Core adds `IsDeleted = 0` by itself (query filter). In Dapper I had to write it myself.
- (add anything else you see in the EF SQL)


## Timing
    	  p50	         p99	        Requests/sec	    Successful (30 s)

EF Core	 1.08 s	     2.82 s	      8.71	              264
Dapper	 190.40 ms	 628.14 ms	    48.82	              1,440

Result: Dapper was about 5.7x faster at p50, 4.5x faster at p99, and handled about 5.6x more requests per second.
No request failed or timed out in either run. (A first try with 50 connections timed out for EF Core.)

##  Dapper vs EF Core

Use EF Core by default, for all writes and for most reads, because it checks our domain rules,
adds the soft-delete filter for us and catches mistakes at compile time. Drop to Dapper only for a
read that is called very often (a hot path) AND where measuring shows EF Core is a real part of the
time, for example because its generated SQL is worse than what we can write, or the query needs
SQL features EF cannot express well. When we use Dapper, it stays on the read side only, it uses
parameters (never string concatenation), it must repeat every filter EF was adding for us
(like IsDeleted = 0), and it needs a test that compares its result with the EF Core version,
because a renamed column breaks Dapper SQL only at runtime.
