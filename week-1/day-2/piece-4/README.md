# Day 2 · Piece 4 — Rich `Quote` model

Built on Day 2 · Piece 3. `Quote` was anemic (just public properties); now it enforces its own rules.

## The rules (invariants)

| Rule | Where it is enforced |
|---|---|
| `Author` is 1-200 characters (after trimming) | `Quote.Create` |
| `Text` is 1-1000 characters (after trimming) | `Quote.Create` |
| `Text` cannot change after creation | private setter, no method changes it |
| Delete is a soft delete (`IsDeleted` flag) | `Quote.Delete()` + EF query filter |

`Quote.Create(author, text)` returns a `Result<Quote>`: either the quote or a `DomainError(Field, Message)`.

## What changed

- `Models/Quote.cs`: private setters, private constructors, `Create` factory, `Delete()`.
- `Models/Result.cs`: the small `Result<T>` and `DomainError` types.
- `Contracts/QuoteResponse.cs`: the JSON shape, so `IsDeleted` is never sent to clients.
- `Extensions/QuoteEndpointsExtensions.cs`: POST uses `Quote.Create`; errors still come back as a 400 `ValidationProblem`.
- `Repositories/QuoteRepository.cs`: `DeleteAsync` loads the quote, calls `quote.Delete()`, saves.
- `Data/QuotesDbContext.cs`: `HasQueryFilter(q => !q.IsDeleted)`, so deleted quotes are hidden everywhere.
- Migration `AddQuoteSoftDelete`: adds the `IsDeleted` column (existing rows get `false`).
- **Removed** `Validation/CreateQuoteValidator` (and its tests + the transient-lifetime test): it repeated the same rules, with a different author limit (100). Two copies of one rule is exactly what this piece removes.

## Things I deliberately did NOT add (avoiding over-engineering)

- No Result/validation NuGet library: `Result<T>` is about 20 lines.
- No `AuthorName` / `QuoteText` value-object classes: two string checks don't need them.
- No MediatR, command handlers or domain events.
- No "restore" / un-delete endpoint: not asked for.

## Tests

- `Tests.Domain/QuoteInvariantTests.cs`: one test per rule (boundaries 1000/1001 and 200/201, empty, trimming, delete, no public setter).
- `QuotesApi.Tests/QuoteSoftDeleteTests.cs`: create, delete, GET returns 404, a second DELETE returns 404, and the row is still in the DB with `IsDeleted = true`. Also: a 1001-character text returns 400.

## Run

```
dotnet test QuotesApi.slnx
```

See [WHY.md](WHY.md) for what the rich model bought over the anemic one.
