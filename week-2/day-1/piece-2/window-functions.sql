/*
  Week 2 - Day 7: Window functions
  Database: the QuotesApi SQL Server database (connection string in user-secrets: ConnectionStrings:Quotes).
  Table used: Quotes (Id, Author, Text, IsDeleted, CreatedAt, OwnerId).

  What a window function is:
  A normal GROUP BY squashes many rows into one row per group.
  A window function (anything with OVER (...)) calculates a value from a group of rows
  but KEEPS every row. So each quote still has its own row, plus the extra calculated column.

    OVER (PARTITION BY x ORDER BY y)
      PARTITION BY x  -> split the rows into groups by x (like GROUP BY, but rows are kept).
                         Without it, the whole result is one group.
      ORDER BY y      -> the order of the rows inside each group.

  Note: EF Core adds "IsDeleted = 0" to every LINQ query automatically (HasQueryFilter),
  but raw SQL does not get that filter, so every query below adds it by hand.

  Note: quotes created before the CreatedAt column was added (piece-1) all have the same
  CreatedAt (the migration time). That is why every ORDER BY on CreatedAt also orders by Id,
  so the result is always the same.
*/


/* ------------------------------------------------------------------------------------
   1. ROW_NUMBER
   Gives 1, 2, 3, ... to the rows of each group. Never gives the same number twice,
   even when two rows are equal.
   Here: number each author's quotes from newest (1) to oldest,
   then keep only the 2 newest quotes of each author ("top N per group").
   ------------------------------------------------------------------------------------ */
WITH NumberedQuotes AS (
    SELECT
        q.Id,
        q.Author,
        q.Text,
        q.CreatedAt,
        ROW_NUMBER() OVER (PARTITION BY q.Author
                           ORDER BY q.CreatedAt DESC, q.Id DESC) AS RowNum
    FROM Quotes q
    WHERE q.IsDeleted = 0
)
SELECT Author, RowNum, Text, CreatedAt
FROM NumberedQuotes
WHERE RowNum <= 2          -- a window function cannot be used in WHERE directly, so the CTE is needed
ORDER BY Author, RowNum;


/* ------------------------------------------------------------------------------------
   2. RANK (compared with ROW_NUMBER and DENSE_RANK)
   Rank the authors by how many quotes they have (most quotes = rank 1).
   The difference shows when two authors have the same count (a tie):
     ROW_NUMBER -> 1, 2, 3, 4   (tie is broken randomly / by the extra ORDER BY)
     RANK       -> 1, 2, 2, 4   (ties share a rank, then the next rank is SKIPPED)
     DENSE_RANK -> 1, 2, 2, 3   (ties share a rank, no gap)
   ------------------------------------------------------------------------------------ */
WITH AuthorCounts AS (
    SELECT Author, COUNT(*) AS QuoteCount
    FROM Quotes
    WHERE IsDeleted = 0
    GROUP BY Author
)
SELECT
    Author,
    QuoteCount,
    ROW_NUMBER() OVER (ORDER BY QuoteCount DESC, Author) AS RowNum,
    RANK()       OVER (ORDER BY QuoteCount DESC)         AS RankNo,
    DENSE_RANK() OVER (ORDER BY QuoteCount DESC)         AS DenseRankNo
FROM AuthorCounts
ORDER BY RankNo, Author;


/* ------------------------------------------------------------------------------------
   3. LAG and LEAD
   LAG(column)  -> the value from the PREVIOUS row in the group.
   LEAD(column) -> the value from the NEXT row in the group.
   For the first row LAG gives NULL, for the last row LEAD gives NULL (there is no row there).
   Here: for each author's quotes in the order they were added, show the previous and
   the next quote, and how many minutes passed since the author's previous quote.
   Without LAG this needs a self-join of Quotes with itself.
   ------------------------------------------------------------------------------------ */
SELECT
    q.Author,
    q.Id,
    q.Text,
    q.CreatedAt,
    LAG(q.Text)  OVER (PARTITION BY q.Author ORDER BY q.CreatedAt, q.Id) AS PreviousQuote,
    LEAD(q.Text) OVER (PARTITION BY q.Author ORDER BY q.CreatedAt, q.Id) AS NextQuote,
    DATEDIFF(MINUTE,
             LAG(q.CreatedAt) OVER (PARTITION BY q.Author ORDER BY q.CreatedAt, q.Id),
             q.CreatedAt) AS MinutesSincePreviousQuote
FROM Quotes q
WHERE q.IsDeleted = 0
ORDER BY q.Author, q.CreatedAt, q.Id;


/* ------------------------------------------------------------------------------------
   4. RUNNING TOTAL with SUM() OVER (ORDER BY ...)
   SUM over a window with ORDER BY adds up the current row and all rows before it.
   Here: quotes added per day, and the running total of all quotes up to that day.

   Why "ROWS UNBOUNDED PRECEDING":
   With only ORDER BY, SQL Server uses RANGE by default. RANGE treats rows with the same
   ORDER BY value as one step, so tied rows all get the same (final) total.
   ROWS counts row by row, which is what a running total means (and it is faster).
   ------------------------------------------------------------------------------------ */
WITH DailyCounts AS (
    SELECT
        CAST(CreatedAt AS DATE) AS Day,
        COUNT(*)                AS QuotesThatDay
    FROM Quotes
    WHERE IsDeleted = 0
    GROUP BY CAST(CreatedAt AS DATE)
)
SELECT
    Day,
    QuotesThatDay,
    SUM(QuotesThatDay) OVER (ORDER BY Day
                             ROWS UNBOUNDED PRECEDING) AS RunningTotal
FROM DailyCounts
ORDER BY Day;


/* ------------------------------------------------------------------------------------
   4b. RUNNING TOTAL per author (PARTITION BY + ORDER BY)
   Every quote row, with "this is the author's Nth quote so far" and the
   overall running total across all authors, side by side.
   PARTITION BY restarts the running total for each author.
   ------------------------------------------------------------------------------------ */
SELECT
    q.Author,
    q.Id,
    q.CreatedAt,
    SUM(1) OVER (PARTITION BY q.Author
                 ORDER BY q.CreatedAt, q.Id
                 ROWS UNBOUNDED PRECEDING) AS AuthorRunningTotal,
    SUM(1) OVER (ORDER BY q.CreatedAt, q.Id
                 ROWS UNBOUNDED PRECEDING) AS OverallRunningTotal
FROM Quotes q
WHERE q.IsDeleted = 0
ORDER BY q.CreatedAt, q.Id;


/* ------------------------------------------------------------------------------------
   5. PER AUTHOR: each quote with a running count and the gap in days since the
      author's previous quote (LAG).

   RunningCount:
     COUNT(*) OVER (PARTITION BY Author ORDER BY CreatedAt ... ROWS UNBOUNDED PRECEDING)
     counts this quote and all of the same author's earlier quotes: 1, 2, 3, ...
     PARTITION BY Author makes the count start again at 1 for every author.

   DaysSincePrevious:
     LAG(CreatedAt) gives the CreatedAt of the author's previous quote.
     DATEDIFF(DAY, previous, current) gives the gap in days.
     The author's first quote has no previous quote, so LAG gives NULL and the gap is NULL.
     Note: DATEDIFF(DAY, ...) counts calendar days crossed (midnights), not full 24 hours,
     so 23:00 -> 01:00 the next day is 1 day.
   ------------------------------------------------------------------------------------ */
SELECT
    q.Author,
    q.Id,
    q.Text,
    q.CreatedAt,
    COUNT(*) OVER (PARTITION BY q.Author
                   ORDER BY q.CreatedAt, q.Id
                   ROWS UNBOUNDED PRECEDING) AS RunningCount,
    DATEDIFF(DAY,
             LAG(q.CreatedAt) OVER (PARTITION BY q.Author ORDER BY q.CreatedAt, q.Id),
             q.CreatedAt) AS DaysSincePrevious
FROM Quotes q
WHERE q.IsDeleted = 0
ORDER BY q.Author, q.CreatedAt, q.Id;


/* ------------------------------------------------------------------------------------
   5b. DEMO for sample rows (optional).
   All quotes created before piece-1 have the same CreatedAt, so query 5 shows a gap of 0
   for them. This block adds a few test quotes on different dates, runs query 5 for only
   those authors, and then ROLLBACK removes the test quotes again.
   Nothing is saved in the database. Run the whole block at once (select all of it).
   ------------------------------------------------------------------------------------ */
BEGIN TRANSACTION;

INSERT INTO Quotes (Author, Text, IsDeleted, CreatedAt, OwnerId) VALUES
    (' Author A', ' quote A1', 0, '2026-12-01T09:00:00', 'local:1'),
    (' Author A', ' quote A2', 0, '2026-12-04T18:00:00', 'local:1'),
    (' Author A', ' quote A3', 0, '2026-12-05T08:00:00', 'local:1'),
    (' Author A', ' quote A4', 0, '2026-12-12T10:00:00', 'local:1'),
    (' Author B', ' quote B1', 0, '2026-12-02T11:00:00', 'local:1'),
    (' Author B', ' quote B2', 0, '2026-12-10T07:30:00', 'local:1');

SELECT
    q.Author,
    q.Text,
    q.CreatedAt,
    COUNT(*) OVER (PARTITION BY q.Author
                   ORDER BY q.CreatedAt, q.Id
                   ROWS UNBOUNDED PRECEDING) AS RunningCount,
    DATEDIFF(DAY,
             LAG(q.CreatedAt) OVER (PARTITION BY q.Author ORDER BY q.CreatedAt, q.Id),
             q.CreatedAt) AS DaysSincePrevious
FROM Quotes q
WHERE q.IsDeleted = 0
  AND q.Author LIKE ' Author%'
ORDER BY q.Author, q.CreatedAt, q.Id;

ROLLBACK TRANSACTION;   -- removes the demo quotes; nothing is saved
