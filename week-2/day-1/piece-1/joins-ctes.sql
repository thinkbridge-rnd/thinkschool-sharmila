/*
  Week 2 - Day 7: Joins and CTEs
  Database: the QuotesApi SQL Server database (connection string in user-secrets: ConnectionStrings:Quotes).
  Tables used: Quotes, Collections, CollectionItem.

  Note: EF Core adds "IsDeleted = 0" to every LINQ query automatically (HasQueryFilter),
  but raw SQL does not get that filter, so every query below adds it by hand.
*/


/* ------------------------------------------------------------------------------------
   1. MAIN QUERY (the Day 7 requirement)
   Each author with their quote count and their most recent quote,
   in one statement, using a CTE and no correlated subquery in the SELECT.
   ------------------------------------------------------------------------------------ */
WITH AuthorQuotes AS (
    SELECT
        q.Author,
        q.Text,
        q.CreatedAt,
        -- Total number of quotes for this author, repeated on each of the author's rows.
        COUNT(*) OVER (PARTITION BY q.Author) AS QuoteCount,
        -- Rank the author's quotes from newest (1) to oldest. Id breaks ties
        -- when two quotes have the same CreatedAt, so the result is always the same.
        ROW_NUMBER() OVER (PARTITION BY q.Author
                           ORDER BY q.CreatedAt DESC, q.Id DESC) AS RowNum
    FROM Quotes q
    WHERE q.IsDeleted = 0
)
SELECT
    Author,
    QuoteCount,
    Text      AS MostRecentQuote,
    CreatedAt AS MostRecentQuoteDate
FROM AuthorQuotes
WHERE RowNum = 1            -- keep only the newest quote of each author
ORDER BY Author;


/* ------------------------------------------------------------------------------------
   For comparison only: the SLOW version the requirement says NOT to write.
   Each subquery in the SELECT is "correlated" (it uses a.Author from the outer row),
   so it runs again for every author: N authors = about 2N reads of the Quotes table.
   ------------------------------------------------------------------------------------
SELECT
    a.Author,
    (SELECT COUNT(*) FROM Quotes q
      WHERE q.Author = a.Author AND q.IsDeleted = 0) AS QuoteCount,
    (SELECT TOP 1 q.Text FROM Quotes q
      WHERE q.Author = a.Author AND q.IsDeleted = 0
      ORDER BY q.CreatedAt DESC) AS MostRecentQuote
FROM (SELECT DISTINCT Author FROM Quotes WHERE IsDeleted = 0) a;
*/


/* ------------------------------------------------------------------------------------
   2. INNER JOIN
   Only rows that match in both tables: quotes that are inside at least one collection.
   A quote in no collection does not appear.
   ------------------------------------------------------------------------------------ */
SELECT
    c.Id   AS CollectionId,
    c.Name AS CollectionName,
    q.Author,
    q.Text
FROM CollectionItem ci
INNER JOIN Collections c ON c.Id = ci.CollectionId
INNER JOIN Quotes q      ON q.Id = ci.QuoteId
WHERE q.IsDeleted = 0
ORDER BY c.Id, q.Id;


/* ------------------------------------------------------------------------------------
   3. LEFT JOIN
   Every collection, even an empty one (it shows 0).
   Change LEFT to INNER and the empty collections disappear - that is the difference.
   ------------------------------------------------------------------------------------ */
SELECT
    c.Id   AS CollectionId,
    c.Name AS CollectionName,
    COUNT(ci.QuoteId) AS QuoteCount     -- COUNT(column) does not count NULLs, so empty = 0
FROM Collections c
LEFT JOIN CollectionItem ci ON ci.CollectionId = c.Id
GROUP BY c.Id, c.Name
ORDER BY c.Id;


/* ------------------------------------------------------------------------------------
   4. RECURSIVE CTE + NON-RECURSIVE CTE + CROSS JOIN + LEFT JOIN
   Quotes added per author per day for the last 7 days, including days with 0 quotes.
   ------------------------------------------------------------------------------------ */
WITH Dates AS (
    -- Recursive CTE.
    -- Anchor: the first day (6 days ago).
    SELECT CAST(DATEADD(DAY, -6, SYSUTCDATETIME()) AS DATE) AS Day
    UNION ALL
    -- Recursive part: add one day to the previous row, stop at today.
    SELECT DATEADD(DAY, 1, Day)
    FROM Dates
    WHERE Day < CAST(SYSUTCDATETIME() AS DATE)
),
Authors AS (
    -- Non-recursive CTE: the list of authors that have at least one quote.
    SELECT DISTINCT Author
    FROM Quotes
    WHERE IsDeleted = 0
)
SELECT
    a.Author,
    d.Day,
    COUNT(q.Id) AS QuotesThatDay
FROM Authors a
CROSS JOIN Dates d                      -- every author x every day (authors x 7 rows)
LEFT JOIN Quotes q                      -- keep the day even when there is no quote
    ON  q.Author = a.Author
    AND CAST(q.CreatedAt AS DATE) = d.Day
    AND q.IsDeleted = 0
GROUP BY a.Author, d.Day
ORDER BY a.Author, d.Day;
