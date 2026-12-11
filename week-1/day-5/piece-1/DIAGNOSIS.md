# Day 5 piece 1: finding a slow endpoint with tracing

Endpoint: `GET /api/collections/{id}/quotes` (a collection with 30 quotes)

| | Before (N+1) | After (fix) |
|---|---|---|
| Spans per request | 63 | 5 |
| Request duration | 1.3 s to 1.66 s | about 100 ms |
| Screenshots | `before-traces-list.png`, `before-trace.png` | `after-traces-list.png`, `after-trace.png` |

## Diagnosis note

This trace showed the slow part was not one big span but 31 SQL spans to QuotesDb, one after another
(about 15-55 ms each in EF Core, 2-4 ms each on SQL Server, 1.66 s in total). Each query appears twice
(an EF Core span and a SqlClient span under it), which is why the trace has 63 spans.
It was an N+1 query: the endpoint loaded the collection, then ran a separate
`SELECT ... WHERE [Id] = @id` for every quote in a loop, so 30 quotes meant 31 database round trips.
I fixed it by loading all the quotes in one query (`WHERE [Id] IN (...)`, the new `GetByIdsAsync`).
After the fix the trace has 2 queries and 5 spans, and the request takes about 100 ms.

## Bonus: KQL (tested in App Insights)

See queries 5 and 6 in `azure/queries.kql`.

- Query 5 (slow endpoints, p95 over 1 second) found `GET /api/collections/{id:int}/quotes` at the top,
  p95 = 1746 ms (`kql-query5.png`).
- Query 6 (N+1 suspects, more than 10 SQL calls per request) found only the same endpoint, with up to
  62 SQL calls in one request: 31 queries, each stored as an EF Core span and a SqlClient span (`kql-query6.png`).
  It takes the endpoint name from `requests` with a join, because `operation_Name` is empty on dependency rows.
