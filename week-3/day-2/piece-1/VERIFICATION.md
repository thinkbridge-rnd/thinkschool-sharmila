-- Week 3 Day 2 Piece 1 - Reactive form + accessibility

1. My brief to the agent :

Add an accessible "Create a quote" form to my Angular 21 app in `quotes-web`. Do not change anything in `quotes-api`.

Rules:
- Standalone components, zoneless, `inject()` only, no NgModule, no `any`.
- Typed Reactive Forms. No Signal Forms and no new npm packages.
- Signals for UI state, `@if` in templates. Code and comments in English.

My real API (Week-1 QuotesAPI):
1. `POST http://localhost:5000/api/quotes` with header `Authorization: Bearer <access_token>`
   - Body: `{ "author": string, "text": string }` (only these two fields)
   - `author`: required, 1 to 200 characters after trimming
   - `text`: required, 1 to 1000 characters after trimming
   - 201: `{ id, author, text }`
   - 400: `{ "errors": { "author": ["message"] } }` or `{ "errors": { "text": ["message"] } }`, one field at a time
   - 401: token missing or expired. 403: no `quotes.write` scope.
2. `POST http://localhost:5000/api/auth/login` with `{ email, password }`
   - 200: `{ access_token, refresh_token, expires_in }`. 401: wrong email or password.

What to build:
- A small sign-in form, because `POST /api/quotes` needs a token. Keep the token only in memory.
- A create form with `author` (input) and `text` (textarea). No other fields.
- Validators that match the API: only spaces is invalid, and length is counted after trimming.
- States: empty, invalid, submitting (block a second submit), success, server error (keep the typed text).
- A 400 message goes under its field. 401, 403, 500 and API not reachable go above the form.
- Accessibility: a `<label>` for every field, `aria-invalid` and `aria-describedby` only while the error is shown, focus on the first wrong field after submit, everything works with the keyboard.
- Unit tests for all of this.

Later I also asked for a simple menu and home page. I kept it without the router.

-- Verification log

Tested by me, on my real API

- Empty: the form opens with no errors and the cursor is in Author. [screenshot](screenshots/1-empty.png)
- Invalid: both fields empty shows "Author is required." and "Quote text is required.", and the cursor moves to Author, the first wrong field. [screenshot](screenshots/2-invalid.png)
- Focus: with only Author filled in, submit moved the cursor to Quote text. [screenshot](screenshots/3-focus-first-error.png)
- Success: the API saved the quote and the form showed "Quote #52004 was saved." [screenshot](screenshots/4-success.png)
- Submitting: on 3G, the form showed "Saving…" and the Network tab showed one `quotes` request (pending). [screenshot](screenshots/5-submitting.png)
- Server error: I stopped the API and submitted. It showed "Cannot reach the Quotes API" and my text stayed in the form. [screenshot](screenshots/6-server-error.png)

-- Accessibility

- Keyboard path: without the mouse, Tab goes Author, Quote text, Create quote button. Enter on the button submits, and the quote was saved.
- Screen reader: not tested by me. Open question: when the cursor is already in the empty Author field and I press Enter, the focus does not move, so a screen reader may not read the new error.
- axe DevTools (WCAG 2.1 AA), scanned by me with both errors showing: 0 issues. [screenshot](screenshots/7-axe.png)
- axe by the agent, in its own browser test: no violations in the empty, invalid and server-error states.

-- Tested by the agent

- Browser test with a fake API that follows my contract: submitting, 400, 401, 500 and success.
- 44 unit tests passed: only spaces, 200/201 and 1000/1001 characters, double submit, 400, 401, 403, 500, API not reachable, aria attributes and focus.

-- Bug caught and fixed

An old server error blocked the form.

- Problem: the API returned 400 for `text`. When only `author` was changed and the form submitted again, no request was sent.
- Cause: the server message was saved on the `text` field with `setErrors()`. Angular removes it only when that same field is edited, so the form stayed invalid.
- How it was found: in the agent's browser test. The unit tests had missed it.
- Fix: `clearServerErrors()` runs the validators again before every submit. A new unit test covers it.

-- What breaks if my quote contract changes

- Field renamed (`text` to `quoteText`): the form still sends `text`, so every submit gets a 400. The API error is for `quoteText`, which the form does not have, so only the general "was not saved (error 400)" message shows. TypeScript does not catch this.
- New required field (for example `source`): every submit gets a 400 with the same general message, until I add the field to the form.
- Tightened length (`author` from 200 to 100): the form still accepts 101 to 200 characters. The API answers 400 and its message shows under Author. Fix: change `MAX_AUTHOR_LENGTH` in `quote.models.ts`.
- `id` renamed in the 201 answer: the quote is saved, but the message says "Quote #undefined was saved."
