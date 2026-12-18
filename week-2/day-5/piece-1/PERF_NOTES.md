# Profile a slow endpoint: GET /api/authors/summary-slow

## Setup
- Data: 50,069 quotes, 516 authors (50,000 added by seed-perf-data.sql)
- Load: `E:\tools\bombardier.exe -c 2 -n 10 -t 15m -l http://localhost:5000/api/authors/summary-slow`
  (10 requests, 2 at a time, 15 minute timeout per request)
- API run in Release, SQL logging turned off during the load test

## Baseline
| p50 | p99 | Requests/sec |
|-----|-----|--------------|
| 50.79 s | 0.92 min (about 55 s) | 0.04 |

All 10 requests succeeded (2xx - 10). One request on its own took 58.5 s (Measure-Command).

First tries with more load could not finish at all:
- 50 connections for 30 s: 0 of 150 requests succeeded, all timed out (bombardier-c50-timeouts.txt).
- 10 connections for 60 s: 1 of 10 succeeded, 9 timed out after about 10 minutes (bombardier-c10-timeouts.txt).

Full output: bombardier-baseline.txt

![bombardier baseline](screenshots/bombardier-baseline.png)

## Offending SQL
Query 1 (runs once):
```sql
SELECT DISTINCT [q].[Author]
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit)
```

Query 2 (runs once per author: 516 times per request, so 517 queries in total):
```sql
SELECT [q].[Id], [q].[Author], [q].[CreatedAt], [q].[IsDeleted], [q].[OwnerId], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit) AND [q].[Author] = @author
ORDER BY [q].[CreatedAt] DESC
```

Proof from the API log: 524 "Executed DbCommand" lines in total = 7 at app startup (migrations, seed user) + 517 for one call to the endpoint.

## Execution plan
![baseline plan](screenshots/baseline-plan.png)

![logical reads](screenshots/logical-reads.png)

Read the plan from right to left:
- Clustered Index Scan on PK_Quotes (92% of the cost): reads the whole table, 50,035 rows came out of it.
- Filter (7%): keeps only the rows where Author = 'Author 7', so 50,035 rows go in and 100 come out.
- Sort (2%): sorts those 100 rows by CreatedAt DESC, because nothing stores them in that order.
- SELECT: returns 100 rows.
- So the database touches about 50,000 rows to return 100. There is no index on Author, so it cannot seek to that author's rows.
- SSMS did not show a Missing Index hint for this small plan, but the scan + filter show that an index on (Author, CreatedAt) is missing.
- Logical reads: 747 pages for ONE per-author query (CPU 141 ms, elapsed 245 ms).
  The endpoint runs this query 516 times, so one request reads about 385,000 pages (about 3 GB) and needs over a minute of CPU.

## Two biggest problems
1. N+1: one request sends 517 queries (1 for the authors + 1 per author, 516 authors).
2. Missing index on Quotes.Author: every one of those queries scans the whole Quotes table.
