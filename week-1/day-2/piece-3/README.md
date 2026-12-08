# Day 2 · Piece 3 — Domain tests for the Collection aggregate

Built on Day 2 · Piece 2. New in this piece: the `Tests.Domain` project.

## What `Tests.Domain` tests

One test per rule the `Collection` aggregate enforces:

| Rule | Test |
|---|---|
| Empty name throws | `Empty_name_throws` |
| Name > 80 chars throws | `Name_longer_than_80_characters_throws` |
| 51st item throws | `Adding_the_51st_item_throws` |
| Duplicate quote ID throws | `Adding_the_same_quote_twice_throws` |
| Removing a non-existent item throws | `Removing_a_quote_that_is_not_in_the_collection_throws` |
| Add then remove leaves zero items | `Adding_then_removing_a_quote_leaves_zero_items` |

The tests use xUnit + FluentAssertions. They create a `Collection` directly: no DbContext,
no web server, no fixtures, no setup methods.

## Code change needed for the tests

`Collection.RemoveItem` used to return `false` when the quote was not there. The rule says it must
throw, so it now throws a `DomainException`. A new `Contains(quoteId)` method lets the DELETE endpoint
check first and still answer **404** (not 400) when the quote is not in the collection.

## Run

```
dotnet test Tests.Domain
```

To see how long each test took:

```
dotnet test Tests.Domain --logger "console;verbosity=normal"
```
