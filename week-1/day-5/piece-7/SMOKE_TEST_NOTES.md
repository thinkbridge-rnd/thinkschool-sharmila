# Day 5 piece 7: smoke test notes

Live URL: https://ca-quotes-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io/

## Endpoints covered by smoke-test.ps1

| Endpoint | Auth | Cases checked |
|---|---|---|
| GET /health | none | 200 "Healthy" (also wakes the app up) |
| GET /api/quotes | none | 200 default paging, 200 page/size, 400 page=0, 400 size=101 |
| GET /api/quotes/{id} | none | 200 new quote, 404 missing, 404 after delete |
| POST /api/quotes | quotes.write | 401 no token, 401 garbage token, 401 unsigned Entra-style token, 400 empty author, 201 + Location |
| DELETE /api/quotes/{id} | quotes.write + owner | 401 no token, 403 someone else's quote, 204 own quote, 404 second delete |
| POST /api/auth/login | none | 400 empty body, 401 wrong password, 200 token pair |
| POST /api/auth/refresh | refresh token | 400 empty body, 200 rotated pair, 401 reused old token, 401 chain revoked, 401 after logout |
| POST /api/auth/logout | refresh token | 204 |
| POST /api/collections | quotes.write | 401 no token, 400 2-letter name, 201 |
| GET /api/collections/{id} | none | 200 with the item, 404 missing |
| GET /api/collections/{id}/quotes | none | 200 contains the quote, 404 missing collection |
| POST /api/collections/{id}/quotes/{quoteId} | quotes.write | 200, 400 duplicate, 404 missing quote |
| DELETE /api/collections/{id}/quotes/{quoteId} | quotes.write | 204, 404 second remove |

Not tested live: a real Entra ID login (needs a token from my tenant) and a token without
quotes.write (our own login always gives both scopes). Both are covered by the automated tests.

## Results

See `smoke-test-results.md` (PASS / FAIL / time per call).

## What feels fragile

<!-- Keep what you saw in your own run, remove what you did not, add your own. -->

- Cold start: the app scales to 0 replicas and the serverless SQL database pauses, so the first
  call took ___ ms. A client with a 30 s timeout would fail on it.
- Collections have no owner check: `POST /api/collections` takes `ownerId` from the body, not
  from the token, and any user with quotes.write can add or remove quotes in anyone's collection.
- There is no DELETE for collections, so every smoke run leaves one test collection behind.
- Logout only revokes the refresh token; the access token keeps working for up to 15 minutes
  (the smoke test deletes its quote with a logged-out access token on purpose).
- Migrations run at app start. A failed migration means the app does not start at all, and with
  more than one replica two copies could run the migration at the same time.
- maxReplicas is 1: one crashed replica = the API is down until it restarts.
- Entra logins depend on login.microsoftonline.com. If it fails 5+ times, the circuit breaker
  opens and Entra users get 401 for 30 s.
- Local runs send telemetry to the same App Insights as the live app.
- Secrets (SQL password, JWT key, smoke-test password) are in plain text in `.azure/quotes-dev/.env`
  on my PC.
