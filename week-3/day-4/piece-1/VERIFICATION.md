# Week 3 Day 4 Piece 1 - Routing, guard and View Transition

1. My brief to the agent

Add routing to my Angular 21 app in `quotes-web`. The app has no router yet: a signal decides which view is shown, and the quote detail is a panel next to the list. Don't change my API.

- List: `GET http://localhost:5000/api/quotes?page=&size=` returns `{ items, page, size, totalCount }`. Each item has `id`, `author`, `text`, `createdAt`, `savedInCollections`.
- Detail: `GET http://localhost:5000/api/quotes/{id}` returns `id`, `author`, `text`, `createdAt`, `collections`. An unknown id gives 404.
- Route param: `:id`, which is the `id` field (int) from the list. So `/quotes/5` calls `GET /api/quotes/5`.
- Every page is lazy with `loadComponent`.
- The detail is its own page. It opens when I clicked a quote, and also from its URL.
- Functional guard (`CanActivateFn`): signed out goes to `/sign-in`, and after sign-in back to the page I asked for.
- The guard is on the create pages, because only `POST /api/quotes` needs a token. Reading is public in my API.
- View Transition between the list row and the detail page.
- Standalone, zoneless, `inject()`, no new packages, unit tests.

2. Verification - tested by me, on my real API

- Lazy loading: I cleared the Network tab on `/quotes` and clicked a quote. The detail page's `chunk-...js` file loaded only then.
- Guard: signed out, I opened `/quotes/new`. It sent me to `/sign-in?returnUrl=%2Fquotes%2Fnew`.
- After sign-in: I came back to the Create quote page. 
- Route param: two different quotes each showed their own text. `/quotes/99999999` shows "was not found".
- View Transition: the row I clicked grew into the detail card.
- Back link: I opened a quote from page 2 and clicked "Back to quotes". It was still page 2. 


Found and fixed

- The first version skipped the animation for Previous / Next with `skipTransition()`. Angular then logged a red `AbortError` in the console on every click. The browser test showed it, the unit tests did not. The special case was removed.

Known limits

- The guard is not security. Browser code can be changed, so the API must check the token, and it does (401).
- The token is only in memory, so a refresh signs me out.
- "Back to quotes" keeps the page number, but not the search text.
- Going back only fades: the list is loaded again, so the row is not there yet when the animation starts.
