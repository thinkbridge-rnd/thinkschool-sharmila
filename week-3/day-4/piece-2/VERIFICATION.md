# Week 3 Day 4 Piece 2 - State with signals and a service

1. My brief to the agent

Move the state of my quote list out of the component into a service with signals. Don't change my API and don't add a store library.

- Feature: the quote list (`/quotes`) with search and paging.
- API: `GET /api/quotes?page=&size=` returns `{ items, page, size, totalCount }`. Each item has `id`, `author`, `text`, `createdAt`, `savedInCollections`.
- Problem now: opening a quote destroys the list component, so my search text is lost when I come back.
- The service has private signals and gives the components read-only ones. Changes only go through its methods.
- Use `computed` for everything that can be worked out: filtered quotes, count, total pages.
- The page number stays in the URL. No second copy in the service.
- A late answer for an old page must not replace the newer one.
- Unit tests for the service.

2. Verification - tested by me, on my real API

- Back to quotes: I searched "Einstein", opened a quote and clicked "Back to quotes". My search was still there.
- Menu: I clicked the Quotes logo and then "Show quotes". The search box was empty.
- Refresh: I pressed F5 on another page and stayed on that page.
- Error: I stopped the API and saw "Cannot reach the Quotes API". After I started it, "Try again" loaded the list.

3. What was wrong and got fixed

- Misleading search (found by me): the box said "Search author or text", but on page 2 it said "Showing 2 of 10 quotes on this page". It only searches the 10 quotes that `GET /api/quotes?page=2&size=10` returned, because my API has no search parameter. The label now says "Search on this page (author or text)".
- Old search stayed (found in the agent's review): the service lives as long as the app, so "Show quotes" in the menu opened a list still filtered by the old search. Now the menu and the home page clear it, and "Back to quotes" keeps it. Three tests failed before the fix and pass now.

4. When I would move to a store

Today, I use Signals and one service to manage the quote list. Only the quote list uses this data, and the menu only clears the search. Everything is handled in one place, so it is easy to understand and maintain. Using a store would make the code more complicated.

I would use SignalStore if many pages, like the quote list, quote details and collections, needed to update the same data. This would avoid writing the same loading and error-handling code again and again.

I would use NgRx for a much bigger application where many developers work together and one action can affect many parts of the application. It also helps us track changes and find bugs.

5. Known limits

- F5 clears the search text, because the service lives only in memory.
- Search looks only at the 10 quotes of the current page, because my API has no search parameter.
