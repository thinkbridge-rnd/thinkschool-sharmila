# Week 3 Day 1 Piece 1 – Signals + zoneless + standalone

## 1. Brief to the agent

Create a new Angular 21 standalone app in E:\thinkschool-sharmila\quotes-web.
Do NOT modify anything in the quotes-api folder.

PROJECT RULES
- Standalone components only: no NgModule anywhere.
- Zoneless change detection: no zone.js in angular.json polyfills or package.json.
- Use inject() for every dependency; no constructor injection.
- State with signal(), derived values with computed(), and one effect().
- Templates use only the built-in control flow: @if, @for (with track), @switch.
  No *ngIf, *ngFor or [ngSwitch].
- Put the API base URL in one config place, not inside the component.
- All code and comments in English. No UI library. Keep it small.

MY REAL API (Week-1 QuotesAPI, ASP.NET Core minimal API, read endpoint is open, no auth)
GET http://localhost:5000/api/quotes?page={page}&size={size}
- page: integer >= 1 (default 1)
- size: integer 1..100 (default 10)
- Invalid page/size returns 400 with a ProblemDetails validation body.

200 response body (camelCase JSON):
{
  "items": [
    {
      "id": number,
      "author": string,
      "text": string,
      "createdAt": string (ISO 8601 date-time),
      "savedInCollections": number
    }
  ],
  "page": number,
  "size": number,
  "totalCount": number
}

GOAL
Build one standalone component, QuoteListComponent, plus a QuoteService that calls the API:
1. Two signals: `quotes` (the items of the current page from the API) and
   `searchTerm` (bound to a text box).
2. A computed value derived from those two signals:
   `filteredQuotes` = quotes whose author or text contains searchTerm (case-insensitive),
   and `visibleCount` = filteredQuotes().length.
3. Render filteredQuotes with @for (track quote.id), showing author, text,
   createdAt (formatted as a date) and savedInCollections.
4. A `status` signal ('loading' | 'error' | 'success') rendered with @switch.
   Inside success, use @if to show:
   - "No quotes yet" when the API returns an empty items list,
   - "No quotes match your search" when items exist but filteredQuotes is empty.
5. Paging with `page` and `totalCount`: Previous/Next buttons, disabled on the
   first and last page; changing page loads that page from the API.
6. One effect() that logs searchTerm whenever it changes, with a comment
   explaining why an effect (a side effect) is used here and not computed().

## 2. Agent output

See `AGENT_OUTPUT.md` (component, service and config code).
Backend change: CORS for `http://localhost:4200` in `quotes-api/QuotesApi/Program.cs`.

## 3. Verification log

Tested on my real API (50,035 quotes).

Code checks

- No NgModule, no zone.js, no `*ngIf`/`*ngFor`, no constructor injection.
- `@for` uses `track quote.id`.
- Field names match the API.

What I tested

- Success: quotes show; "Page 1 of 5004 (50035 quotes)". [screenshot](screenshots/1-success.png)
- Loading: 3G throttling shows "Loading quotes…". [screenshot](screenshots/2-loading.png)
- Error: API stopped shows "Cannot reach the Quotes API". [screenshot](screenshots/3-error.png)
- Try again: after restarting the API, quotes load again.
- No match: search `zzz` shows "No quotes match your search". [screenshot](screenshots/4-no-match.png)
- Paging: Next opens page 2, Previous gets enabled. [screenshot](screenshots/5-page-2.png)
- Unit tests: 12 passed.

computed() updating

- Search `einstein` shows "Showing 2 of 10" (searchTerm changed). [screenshot](screenshots/6-search-einstein.png)
- New page re-filters with the same search (quotes changed, unit test).
- effect() logs every search change in the Console. [screenshot](screenshots/7-effect-console.png)

Bugs I caught

1. While loading, it showed "Page 1 of 1 (0 quotes)". Fixed: page text hidden until the first page loads.
2. `createdAt` comes without `Z`, so time was read as local (5h30 off). Fixed: the service reads it as UTC.

Limitation

Search works only on the current page (the API has no search parameter).

If the API contract changes

- Field renamed (e.g. `text`): value shows empty; TypeScript does not catch it at runtime.
- `items` removed: list fails to load.
- `totalCount` renamed: paging breaks.
- Login added to GET: 401, app shows the error.

Zoneless in short

No zone.js. Angular updates the screen only when a signal used in the template changes or a template event fires. So all state is in signals.
