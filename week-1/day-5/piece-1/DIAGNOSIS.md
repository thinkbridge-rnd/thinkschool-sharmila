This trace showed the slow part was not one big span but 31 SQL spans to QuotesDb, one after another
(about 15-55 ms each in EF Core, 2-4 ms each on SQL Server, 1.66 s in total). Each query appears twice
(an EF Core span and a SqlClient span under it), which is why the trace has 63 spans.
It was an N+1 query: the endpoint loaded the collection, then ran a separate
`SELECT ... WHERE [Id] = @id` for every quote in a loop, so 30 quotes meant 31 database round trips.
I fixed it by loading all the quotes in one query (`WHERE [Id] IN (...)`, the new `GetByIdsAsync`).
After the fix the trace has 2 queries and 5 spans, and the request takes about 100 ms