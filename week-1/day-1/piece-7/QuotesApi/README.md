# QuotesApi — Day 1 · Piece 7 (built on Piece 3)

ASP.NET Core 10 minimal API with EF Core + SQLite.

## Run

```
dotnet run
```

EF Core migrations are applied automatically at startup (`Database.MigrateAsync()`), so a fresh clone
needs no `dotnet ef database update`. The API listens on `http://localhost:5000`.

## Endpoints

| Method | Route | Success | Errors |
|---|---|---|---|
| GET | `/api/quotes?page=1&size=10` | 200 `{ items, page, size, totalCount }` | 400 ValidationProblemDetails |
| POST | `/api/quotes` body `{ "author", "text" }` | 201 + `Location` header | 400 ValidationProblemDetails |
| GET | `/api/quotes/{id}` | 200 | 404 ProblemDetails |
| DELETE | `/api/quotes/{id}` | 204 | 404 ProblemDetails |

## How each hard requirement is met

| Requirement | Where |
|---|---|
| EF Core migrations applied at startup | `Program.cs` (`MigrateAsync`) |
| DI with `IQuoteRepository` scoped | `Extensions/InfrastructureExtensions.cs` (`AddScoped`) |
| Validation returning `ValidationProblemDetails` | `Extensions/QuoteEndpointsExtensions.cs` (`Results.ValidationProblem`) |
| Cancellation tokens flowing into EF queries | every endpoint takes `CancellationToken` → repository → `ToListAsync(ct)`, `SaveChangesAsync(ct)`, … |
| Structured logging via `ILogger<T>` | `Repositories/QuoteRepository.cs` (`"Created quote {QuoteId}"`) |
| Exception middleware returning `ProblemDetails` | `Middleware/ExceptionHandlingMiddleware.cs` |
| `Program.cs` under 120 lines, split into `AddInfrastructure()` and `MapQuoteEndpoints()` | `Program.cs` (24 lines) |

## curl -i output

Request bodies are kept in small JSON files so the same commands work in both cmd and PowerShell:

- `quote.json`: `{"author":"Donald Knuth","text":"Premature optimization is the root of all evil."}`
- `bad-quote.json`: `{"author":"","text":""}`

### 1. POST /api/quotes → 201 Created

```
> curl.exe -i -X POST http://localhost:5000/api/quotes -H "Content-Type: application/json" --data "@quote.json"
HTTP/1.1 201 Created
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 02:32:55 GMT
Server: Kestrel
Location: /api/quotes/5
Transfer-Encoding: chunked

{"id":5,"author":"Donald Knuth","text":"Premature optimization is the root of all evil."}
```

### 2. GET /api/quotes?page=1&size=10 → 200 OK

```
> curl.exe -i "http://localhost:5000/api/quotes?page=1&size=10"
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 02:32:55 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"items":[{"id":2,"author":"Shaymachi Aai","text":"Great Novel."},{"id":3,"author":"A. P. J. Abdul Kalam","text":"Dream, dream, dream. Dreams transform into thoughts and thoughts result in action."},{"id":5,"author":"Donald Knuth","text":"Premature optimization is the root of all evil."}],"page":1,"size":10,"totalCount":3}
```

### 3. GET /api/quotes/{id} → 200 OK

```
> curl.exe -i http://localhost:5000/api/quotes/3
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 02:35:05 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"id":3,"author":"A. P. J. Abdul Kalam","text":"Dream, dream, dream. Dreams transform into thoughts and thoughts result in action."}
```

### 4. DELETE /api/quotes/{id} → 204 No Content

```
> curl.exe -i -X DELETE http://localhost:5000/api/quotes/5
HTTP/1.1 204 No Content
Date: Tue, 08 Dec 2026 02:34:05 GMT
Server: Kestrel
```

### Error cases

#### GET after DELETE → 404 ProblemDetails

```
> curl.exe -i http://localhost:5000/api/quotes/5
HTTP/1.1 404 Not Found
Content-Type: application/problem+json
Date: Tue, 08 Dec 2026 02:34:08 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Quote not found","status":404,"detail":"No quote exists with id 5.","traceId":"00-369e5d331efe01a2d0f4292b5c9fda7f-80fef700069751b2-00"}
```

#### POST with empty author and text → 400 ValidationProblemDetails

```
> curl.exe -i -X POST http://localhost:5000/api/quotes -H "Content-Type: application/json" --data "@bad-quote.json"
HTTP/1.1 400 Bad Request
Content-Type: application/problem+json
Date: Tue, 08 Dec 2026 02:32:56 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"errors":{"author":["Author is required."],"text":["Quote text is required."]},"traceId":"00-e7a842d473afbd4a61b32f4f5c82f2d1-6260ed2cd4faba07-00"}
```

---

## Piece 7: `Collection` aggregate

A user can make a named collection of quotes (max 50) and add or remove quotes in it.

### New endpoints

| Method | Route | Success | Errors |
|---|---|---|---|
| POST | `/api/collections` body `{ "name", "ownerId" }` | 201 + `Location` | 400 ProblemDetails (name not 3-80 chars, missing ownerId) |
| GET | `/api/collections/{id}` | 200 | 404 ProblemDetails |
| POST | `/api/collections/{id}/quotes/{quoteId}` | 200 | 400 ProblemDetails (duplicate, over 50), 404 (collection or quote missing) |
| DELETE | `/api/collections/{id}/quotes/{quoteId}` | 204 | 404 ProblemDetails (collection missing, quote not in it) |

### How each requirement is met

| Requirement | Where |
|---|---|
| `Collection` entity: `Id`, `Name`, `OwnerId`, `Items` | `Models/Collection.cs` |
| `CollectionItem` value object (`QuoteId`, `AddedAt`), immutable | `Models/CollectionItem.cs` (positional `record`) |
| Invariants: name 3-80, max 50 items, no duplicate QuoteId | `Collection` constructor and `AddItem`, which throw `DomainException` |
| `ICollectionRepository` with `GetById`, `Add`, `Update`, `Delete` | `Repositories/ICollectionRepository.cs`, `Repositories/CollectionRepository.cs` |
| EF owned types for `CollectionItem` | `Data/QuotesDbContext.cs` (`OwnsMany`) + migration `AddCollections` |
| All mutation through the aggregate root | `Extensions/CollectionEndpointsExtensions.cs` calls `collection.AddItem` / `RemoveItem`; the items list is private |
| 400 ProblemDetails on any invariant break | `Middleware/ExceptionHandlingMiddleware.cs` (`catch (DomainException)`) |
| Extra safety net | unique index on (`CollectionId`, `QuoteId`) in `QuotesDbContext` |

### How to test: adding the same quote twice → 400 ProblemDetails

With the API running, create a collection, then add the same quote to it twice
(use ids that exist in your database):

```
curl.exe -i -X POST http://localhost:5000/api/collections -H "Content-Type: application/json" -d "{\"name\":\"Morning motivation\",\"ownerId\":\"sharmila\"}"
curl.exe -i -X POST http://localhost:5000/api/collections/{collectionId}/quotes/{quoteId}
curl.exe -i -X POST http://localhost:5000/api/collections/{collectionId}/quotes/{quoteId}
```

The first add returns `200 OK`. The second returns `400 Bad Request` with
`Content-Type: application/problem+json` and `"detail": "Quote {quoteId} is already in this collection."`
