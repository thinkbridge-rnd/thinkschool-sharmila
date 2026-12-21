# Week 3 Day 1 Piece 2 – Quote list + detail

## 1. My brief to the agent

Add a quote detail view to my Angular 21 app in `quotes-web`. Don't change anything in `quotes-api`.

Rules:
- Standalone components, zoneless, `inject()` only, no NgModule.
- No `any`. Every model must be typed.
- Use signals for loading, error and data.
- Use `@if`, `@for` (with track) and `@switch` in templates.
- Code and comments in English.

My real API (Week-1 QuotesAPI, no login needed for reading):
1. List: `GET http://localhost:5000/api/quotes?page={page}&size={size}`
   returns `{ items: [{ id, author, text, createdAt, savedInCollections }], page, size, totalCount }`
2. Detail: `GET http://localhost:5000/api/quotes/{id}`
   returns `{ id, author, text, createdAt, collections: string[] }`
   or 404 "Quote not found" if the quote doesn't exist or was deleted.
   Note: detail has `collections` (names), not `savedInCollections` (a number).

What to build:
- A typed `QuoteDetails` model and `getQuote(id)` in `QuoteService`.
- A `QuoteDetailComponent` with an input `quoteId` and three signals: `loading`, `error`, `quote`.
- Clicking a quote in the list shows its details next to the list.
- Show loading, error (404 and API down) with a Try again button, the quote with its
  collections, and "Not in any collection yet" when it has none.
- If I click quote A and then quote B quickly, A's late answer must not replace B.
  Cancel the old request.
- Unit tests for loading, error, empty and this race.

## 3. Verification log

I tested on my real API (50,035 quotes).

--What I checked in the code

- No `any`, no NgModule, no zone.js, no `*ngIf` / `*ngFor`, no constructor injection.
- `@for` has `track`.
- Field names match my API: detail uses `collections`, the list uses `savedInCollections`.
- Signals: detail has `loading`, `error`, `quote`. The list has `status`, `errorMessage`, `quotes`.

-What I tested in the browser

- Detail: clicked quote #1002, it showed text, author, date and collections. Clicking #1004 changed the panel. [screenshot](screenshots/1-detail-empty.png) [screenshot](screenshots/2-select-another.png)
- Empty: #1002 is in no collection, so it showed "Collections (0) – Not in any collection yet". [screenshot](screenshots/1-detail-empty.png)
- Loading: with 3G on, the list showed "Loading quotes…" and the panel showed "Loading quote #1002…". [screenshot](screenshots/3-loading.png) [screenshot](screenshots/6-detail-loading-retry.png)
- Error: I stopped the API and clicked a quote. It showed "Cannot reach the Quotes API" with Try again. [screenshot](screenshots/4-error-try-again.png)
- Try again: after starting the API, Try again sent a new request for #1002. [screenshot](screenshots/6-detail-loading-retry.png)
- Race: with 3G on, I clicked 1002 and then 1003 fast. The Network tab showed `1002 (canceled)` and `1003 200`. Only the last click can fill the panel. [screenshot](screenshots/5-race-canceled.png)
- 404: checked with a unit test (unknown id shows "Quote #N was not found").
- Unit tests: 22 passed.

--Bug found in review and fixed

If a quote failed to load, clicking the same quote again did nothing. The reason: setting a signal to the same value doesn't trigger anything, so no new request was sent. A test showed the bug, then the
agent added a Try again button that loads the same quote again. Now the test passes.

--What breaks if my API changes

- `collections` renamed or changed to a number: the collections list breaks. TypeScript can't catch this at runtime.
- 404 changed to 200 with empty data: the panel shows nothing instead of "not found".
- Login added to `GET /api/quotes/{id}`: every click shows an error (401).
- `id` changed from number to text: the models are wrong and need updating.
