# Piece 5 — Strategy-pattern validation rules

Starting point: a copy of the Piece 4 `OrderApi` + `OrderApi.Tests`.
To see only what Piece 5 changed (run from the repo root):

```
git diff --no-index week-1/day-1/piece-4/OrderApi week-1/day-1/piece-5/OrderApi
git diff --no-index week-1/day-1/piece-4/OrderApi.Tests week-1/day-1/piece-5/OrderApi.Tests
```

## What changed

| File | Change |
|---|---|
| `Services/Validation/IOrderRule.cs` | NEW: the strategy interface + `OrderValidationContext` (request, customer, products) |
| `Services/Validation/*Rule.cs` | NEW: 5 rules: `CustomerCanOrderRule`, `ItemListRule`, `QuantityRangeRule`, `ProductAvailableRule`, `StockAvailableRule` |
| `Services/Validation/OrderRuleRegistration.cs` | NEW: the one list of rules (`AddOrderRules()`), used by Program.cs and the tests |
| `Services/OrderService.cs` | Gets `IEnumerable<IOrderRule>` from DI, runs them all, throws once. Removed `ValidateCustomer`, `ValidateItemList`, `TryGetValidProduct` |
| `Program.cs` | `builder.Services.AddOrderRules();` |
| `OrderApi.Tests/OrderServiceTests.cs` | `CreateService` passes the rules; helpers made `internal` so the new test class can reuse them |
| `OrderApi.Tests/OrderValidationRuleTests.cs` | NEW: 3 Copilot-round tests (negative quantity, same product on two lines, inactive customer + bad quantity) |
| `OrderApi.Tests/ReviewFixTests.cs` | NEW: 4 tests for the bugs found in the Claude Code reviews (overflow, double errors, price 0, missing product guard) |

## How to add a new rule (the point of the pattern)

1. Add `Services/Validation/MyNewRule.cs` that implements `IOrderRule`.
2. Add `services.AddScoped<IOrderRule, MyNewRule>();` in `OrderRuleRegistration`.

`OrderService.cs` does not change.

## Behaviour changes to know about

- **All errors come back together.** Before, an unknown or inactive customer stopped validation
  before the lines were checked. Now the client gets the customer errors *and* the line errors in
  one 400.
- **The product query now runs even when the customer is invalid.** That's one extra DB call on a
  request that will fail anyway. I accepted it to keep the service simple.
- **Stock is checked per product, not per line.** Same result as Piece 4 (which reduced stock inside
  the loop), but now on purpose and with a test.

## What would break this

- Removing `CustomerCanOrderRule` from the list: the service throws `InvalidOperationException` (500).
  It fails loudly on purpose instead of hitting a null customer.
- Removing `ProductAvailableRule`: the service throws `InvalidOperationException` (500) for an unknown product.
- Rules that need the database later will run one query each. Then the context should load the data
  up front, or the rule needs to be async.
- Two requests at the same moment can still both pass the stock rule (no locking). That was already true in Piece 4.

## Claude Code review: what I fixed and what I pushed back on

I ran `claude` on piece-5 and asked it to review the validation. Results:

| Review point | Decision |
|---|---|
| Bug 1: `group.Sum` on int can overflow (500 instead of 400) when the service is called directly | **Fixed.** Sum as `long`, and only count lines with a valid quantity. Test: `ReviewFixTests` |
| Bug 2: inactive product with low stock gets TWO errors (Piece 4 gave one) | **Fixed.** `StockAvailableRule` skips unavailable products. Test: `ReviewFixTests` |
| No guard at `products[line.ProductId]` (KeyNotFoundException if `ProductAvailableRule` is removed) | **Fixed.** Same clear `InvalidOperationException` as the customer guard |
| "OrderService does not change" is not fully true: some rules are required | **Accepted.** Documented in `IOrderRule.cs`: `CustomerCanOrderRule` + `ProductAvailableRule` are required |
| Strategy pattern is over-engineered for 5 fixed rules | **Pushed back.** The exercise asks for it, and new rules are expected. Kept it small: no base class, no ordering, no async |
| Bug 3: `MaxDistinctItems` counts lines, not distinct products | **Not changed.** Same as Piece 4 (pre-existing). A real fix changes API behaviour, so it should be its own commit |
| Bug 4: quantity error doesn't say which line | **Not changed.** Same message as Piece 4; changing it breaks clients/tests. Good follow-up |
| Bug 5: null lines filtered in two places | **Not changed.** Small duplication, no wrong behaviour |
| `ThrowIfAny` does an extra `ToList()` | **Not changed.** Pre-existing, harmless |

### Second review (after the fixes)

| Review point | Decision |
|---|---|
| The fix made `StockAvailableRule` copy the quantity and product checks from the other two rules | **Fixed** (by Claude Code): shared `OrderValidationContext.ValidLines`; `StockAvailableRule` uses it |
| Price <= 0 + low stock still gave two errors | **Fixed** by `ValidLines` (`Price: > 0`). Test: `ReviewFixTests` |
| No test for the product guard | **Added.** Test removes `ProductAvailableRule` and expects a clear `InvalidOperationException` |
| Items 1-4 from the first review | **Still pushed back**, same reasons as above |

Honest caveat: `ValidLines` still repeats the conditions of `QuantityRangeRule` and `ProductAvailableRule`
(they need their own checks to produce separate error messages). The duplication moved to ONE place with a
warning comment; it is not gone. Total: 11 tests (10 unit + 1 integration).

## Suggested commit message (rewrite it in your own words: rule 1)

```
Move order validation into strategy-pattern rule classes

I moved the customer, item, quantity, product and stock checks out of OrderService
into five IOrderRule classes that DI injects, so the service just runs them and
throws one error list. I did this so a new business rule is a new class plus one
registration line, without editing OrderService. What could break: errors are now
all returned together, and removing the customer or product rule from the list
turns a 400 into a 500.
```
