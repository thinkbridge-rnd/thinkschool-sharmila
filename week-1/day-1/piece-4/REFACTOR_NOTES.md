REFACTOR_NOTES — OrderController.cs

## What is in this folder

| Path | What it is |
|---|---|
| `PROMPT.md` | The exact prompt I gave the AI to generate the legacy code |
| `OrderController.cs` (root) | The AI-generated legacy file, saved **as-is, never edited** |
| `REFACTOR_NOTES.md` | This file — smells found *before* changing any code, and the plan |
| `OrderApi/` | The refactored API (Controller → Service → Repository, wired with DI) |
| `OrderApi.Tests/` | 3 unit tests + 1 integration test (`WebApplicationFactory`) |
| `OrderApi.slnx` | Solution file, so `dotnet test` works from this folder |

Run everything with:

```bash
dotnet test OrderApi.slnx
```

---

## Part 1 — Smells I found by reading the original (before changing a line)

I read the whole 372-line `OrderController.cs` first. Almost all the order work happens inside **one** action method, `CreateOrder`.

| # | Smell (what I saw) | Where in the original | Consequence (why it matters) | Intended fix |
|---|---|---|---|---|
| 1 | **God method** – one action does validation, pricing, coupons, payment, saving, stock and customer updates | Whole `CreateOrder` (~320 lines) | Hard to read, change or test; any change risks breaking something unrelated | Split into Controller (HTTP) / Service (business rules) / Repository (database) |
| 2 | **Business logic in the controller** – tax, discounts, shipping, totals | Pricing section | Business rules can only be tested by sending HTTP requests | Move to `OrderService` |
| 3 | **Controller talks to `DbContext` directly** | `_db.Customers…`, `_db.SaveChanges()` | Cannot unit-test without a real database; HTTP layer tied to EF Core | `IOrderRepository` / `OrderRepository`, injected through DI |
| 4 | **Four empty `catch { }` blocks** | Payment block, order save, stock save, customer save | Failures disappear silently. If saving the order fails, the API still says `success = true` with `orderId = 0` | Remove the `try` where nothing can throw; catch only `DbUpdateException`, log it and rethrow. Global handler returns 500 |
| 5 | **Sync EF calls inside an `async` method** – `FirstOrDefault()`, `SaveChanges()` | Everywhere | The method is `async` but never `await`s anything (compiler warning CS1998). Each DB call blocks a thread-pool thread, so the API handles fewer requests under load | `FirstOrDefaultAsync`, `ToListAsync`, `SaveChangesAsync` with `await` |
| 6 | **No `CancellationToken`** | Action signature | If the client disconnects, the server keeps querying the database for nothing | Accept `CancellationToken` in the action and pass it all the way to EF |
| 7 | **Returns `Task<object>` with anonymous objects** | Every `return new { … }` | No contract for clients, nothing in OpenAPI, typos in property names are not caught by the compiler | `ActionResult<OrderResponse>` + `OrderResponse` record |
| 8 | **Always HTTP 200**, even for errors (`success = false` in the body) | Validation returns | Clients, proxies and monitoring think failed orders succeeded | 201 Created + `Location` header on success, 400 `ValidationProblemDetails` on bad input, 500 for unexpected errors |
| 9 | **BUG – null dereference**: `request.CustomerId` and a DB query run *before* `if (request == null)` | Top of `CreateOrder` | A null body crashes with `NullReferenceException`; the null check is dead code | Check for null first (`ArgumentNullException.ThrowIfNull`); `[ApiController]` also returns 400 for an empty body |
| 10 | **BUG – off-by-one in stock check**: `StockQuantity < line.Quantity - 1` | Product loop | With 4 in stock, an order for 5 is **accepted** → overselling | `StockQuantity < line.Quantity` |
| 11 | **Four separate `SaveChanges()` calls** (coupon, order, stock, customer) | Coupon block and end of method | Partial saves: the coupon usage is counted even if the order then fails; the order can be saved while the stock is not | Change everything in memory, then save **once** — one `SaveChanges` is one database transaction (all or nothing) |
| 12 | **N+1 queries** – one product query per order line, then again when reducing stock | Product loop, stock loop | 50 lines = 100+ database round trips | Load all products in one `WHERE Id IN (…)` query |
| 13 | **Magic numbers and strings** – `0.0825m`, `75`, `9.99m`, `14.99m`, `19.95m`, `200`, `0.03m`, `"EXPRESS"`, `"CARD"`, `"PERCENT"`, `"BackOrder"` | Pricing, shipping, payment | Nobody knows what `0.0825m` means; changing a rule means hunting through code | `OrderRules` and `OrderStatus` constants with names |
| 14 | **Inconsistent / scattered validation** – some checks return early, some collect errors, the last `if (errorList.Count > 0)` can never be true | Throughout | Hard to know which rules exist; dead code confuses readers | Validation helpers in the service that collect all errors and throw one `OrderValidationException` |
| 15 | **Pointless `try/catch` around code that cannot throw** (creating a payment reference string) | Payment block | Gives a false feeling of safety and hides real intent | Removed the `try` completely |
| 16 | **Too many unclear local variables** – 18 variables declared at the top (`notes`, `isVip`, `inventoryUpdated`, `couponWasUsed`…) | Top of method | You must keep the whole method in your head to know what each variable is at any point | Small private methods with clear names (`CalculateShipping`, `BulkDiscountFor`, `ApplyCouponAsync`…) |
| 17 | **String concatenation for messages** (`notes += product.Name + " may ship later. "`) | Loop and coupon | One long string of warnings that clients cannot use as a list | `List<string>` warnings, returned as an array |
| 18 | **No logging at all** | Whole file | When something goes wrong in production there is no trace | `ILogger` in controller, service and repository |
| 19 | **EF entity / internal data mixed with the API shape** | Response built by hand from entity fields | Risk of leaking internal fields (e.g. `InternalNote`) if someone returns the entity | Separate `OrderResponse` DTO |
| 20 | **Zero tests** | — | No safety net: nobody could refactor this without fear | 3 unit tests + 1 integration test, each pinning a bug from the original |

---

## Part 2 — What I changed (the refactor)

### New structure

```
OrderApi/
├── Controllers/OrderController.cs     HTTP only: POST /api/orders, GET /api/orders/{id}
├── Services/IOrderService.cs
├── Services/OrderService.cs           all business rules
├── Services/OrderRules.cs             named constants (was: magic numbers)
├── Repositories/IOrderRepository.cs
├── Repositories/OrderRepository.cs    all EF Core code
├── Exceptions/OrderValidationException.cs
├── Models/  (entities + CreateOrderRequest + OrderResponse)
├── Data/ApplicationDbContext.cs
└── Program.cs                         DI registration + global exception handler
```

Request flow: `OrderController` → `IOrderService` → `IOrderRepository` → `ApplicationDbContext` → SQLite. Each arrow is a constructor parameter supplied by dependency injection (`AddScoped` in `Program.cs`).

### How the empty catches were replaced

| Original empty catch | Now |
|---|---|
| Around creating the card payment reference | `try` removed — that code cannot throw |
| Around saving the order | `catch (DbUpdateException ex)` in the repository → **log + `throw;`** |
| Around saving stock | No separate save any more — part of the single save above |
| Around saving customer stats | No separate save any more — part of the single save above |
| *(new)* in the controller | `catch (OrderValidationException)` only → 400. Everything else goes to `UseExceptionHandler()` → logged + 500 ProblemDetails |

### Behaviour I kept on purpose

A refactor should change **structure**, not **behaviour**. So the pricing rules are the same as the original: bulk discounts (5 % at 10+, 2 % at 5+), 8.25 % tax on taxable lines, VIP 3 % over 200, shipping 9.99 / 14.99 back-order / free, +19.95 express, coupon rules (case-insensitive code, percent or fixed), price override only for allowed customers, `AwaitingPayment` for invoices, stock reduced by the ordered quantity.

### Behaviour I changed on purpose (bug fixes)

1. Stock check off-by-one fixed.
2. Null request no longer crashes.
3. Failures are no longer reported as success.
4. Coupon usage is only counted when the order is really saved.
5. Correct HTTP status codes (201 / 400 / 500) instead of always 200.
6. `ShippingMethod`, `PaymentMethod` and coupon type are compared case-insensitively.

---

## Part 3 — Tests: fail on the original, pass after

| Test | Type | What the original did | Why it now passes |
|---|---|---|---|
| `CreateOrder_WhenStockIsOneLessThanQuantity_RejectsOrder` | Unit | Accepted 5 items with 4 in stock (`4 < 4` is false) | Check is `StockQuantity < Quantity` |
| `CreateOrder_WhenRequestIsNull_ThrowsArgumentNullException` | Unit | `NullReferenceException` on `request.CustomerId` | Null check happens first |
| `CreateOrder_WhenSavingFails_DoesNotSwallowTheException` | Unit | `catch { }` swallowed the DB error and returned success | Repository logs and rethrows, service does not catch |
| `PostOrder_WithValidOrder_Returns201WithTypedBodyAndSavesEverything` | Integration (`WebApplicationFactory<Program>`) | Returned **200** with an anonymous object | Returns **201 Created** + `Location` + typed `OrderResponse`; checks that order, stock (10 → 8) and customer `OrderCount` were saved together |

The unit tests use a hand-written `FakeOrderRepository`, so they need no database. The integration test starts the real app with a fresh temporary SQLite file per run, so it never touches `orders.db` and can be run again and again.

---

## Part 4 — Things I would do next (out of scope for today)

- Use EF Core migrations instead of `EnsureCreated`.
- Round money values to 2 decimal places in one place.
- Protect stock with optimistic concurrency (two people buying the last item at the same time).
- Move payment into its own `IPaymentService` when real payment is added.
- The brief says "minimal API" but asks for an `OrderController.cs`; I kept the controller style so the before/after comparison is one-to-one.
