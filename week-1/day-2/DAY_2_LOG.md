Daily Learning Report – Thinkschool Program

Piece 1 – Dependency Injection Lifetimes and IClock

Start Time: 2:00 PM
Completion Time: 3:30 PM
Tasks Completed: Yes

What I Learned:

I learned the three dependency injection lifetimes in ASP.NET Core. Singleton creates one instance for the whole life of the app, Scoped creates one instance per HTTP request, and Transient creates a new instance every time it is requested. In the Quotes API I registered IClock (SystemClock) as a singleton, the repositories and DbContext as scoped, and a new CreateQuoteValidator as transient.I created an IClock abstraction and used it instead of DateTime.UtcNow, so tests can use a fake clock with a fixed time and check the exact value. I wrote tests that use a FakeClock and tests that check each lifetime. I also turned on ValidateScopes and ValidateOnBuild so the app refuses to start if a singleton depends on a scoped service like the DbContext.

Challenges Faced:

The main challenge was understanding the difference between the three lifetimes and when to use each one. It was also difficult to understand why a singleton holding a scoped DbContext is dangerous, because it can mix data between different requests without showing any error.I verified the work by running the tests and by calling the API with curl, where the addedAt time matched the current UTC time.

Piece 2 – Async and Cancellation (CancellationToken)

Start Time: 3:56 PM
Completion Time: 5:12 PM
Tasks Completed: Yes

What I Learned:

I learned why async/await is used: when the code waits for the database, await frees the thread so it can serve other requests instead of standing idle. I learned that a CancellationToken is the "stop" signal that ASP.NET fires when the client closes the request, and that it only works if it is passed through every layer: endpoint, repository and EF Core. I made sure every async method that does I/O takes the CancellationToken as its last parameter, including GetQuotesAsync (page and size became nullable so ct could be last) and WriteProblemAsync in the middleware. The middleware now returns 499 (client closed request) when the client cancels, instead of an empty 200, and still returns 500 if something was cancelled while the client is still there. I also replaced app.Run() with await app.RunAsync() so the main thread is not blocked. I wrote a test with WebApplicationFactory and a slow fake repository: it sends GET /api/collections/1, cancels in the middle, and checks the server answered 499 and the work never completed.

Challenges Faced:

At first I did not understand what async and cancellation were, or what the exercise was asking. It was hard to understand how a test can cancel a request "in the middle" when the real database answers in a millisecond; a fake repository with a 30-second Task.Delay that respects the token solved this. When running the app, port 5000 was already in use by another running instance. When pushing, GitHub had newer commits, so I had to pull with rebase and fix a modify/delete conflict on day-2/piece-1/README.md. I verified the work with dotnet test (13 tests passed) and by calling the quotes and collections endpoints with curl.

Piece 3 – Domain Tests for the Collection Aggregate

Start Time: 5.30 PM
Completion Time: 6.27 PM
Tasks Completed: Yes

What I Learned:

I learned how to test business rules directly on the Collection class, without a database or web server. I made a Tests.Domain project with 6 tests, one for each rule: empty name, name too long, more than 50 quotes, duplicate quote, removing a missing quote, and add then remove. I also changed RemoveItem to throw an error when the quote is not in the collection.

Challenges Faced:

It was hard at first to understand how domain tests are different from API tests. After changing RemoveItem, the DELETE endpoint would have returned 400 instead of 404, so I added a Contains check to keep it at 404. All 6 tests passed.

Piece 4 – Rich Quote Domain Model

Start Time: 6:35 PM
Completion Time: 8:04 PM
Tasks Completed: Yes

What I Learned:

I learned the difference between an anemic model (only public get/set) and a rich model that protects its own rules. Now a Quote can only be made with Quote.Create, which checks author (1-200 characters) and text (1-1000 characters) and returns a Result. Text cannot be changed after creation, and delete is now a soft delete that only sets IsDeleted.

Challenges Faced:

I found that the old validator allowed only 100 characters for author while the rule was 200, so I removed it to keep the rules in one place. I had to add a query filter so deleted quotes are hidden everywhere, and a migration for the IsDeleted column. I added domain tests for each rule and API tests for soft delete.

Piece 6 – JWT Login and Protecting Endpoints

Start Time: 9:00 PM
Completion Time: 10:30 PM
Tasks Completed: Yes

What I Learned:

I added a login endpoint that returns a JWT, and a Users table where passwords are stored as BCrypt hashes, never as plain text. The token is signed with HS256 using a 256-bit key from user-secrets, not from the code. POST and DELETE on /api/quotes now need a token, and GET stays open. I tested it with curl: no token gave 401, a valid token gave 201, and an expired token gave 401 with the "token expired" header. All 46 tests passed.

Challenges Faced:

The app did not start at first because no signing key was saved on my machine, so I created one with dotnet user-secrets. I also had to set ASPNETCORE_ENVIRONMENT to Development so the secrets would load, and delete the old database because it had a user with a different password.

Piece 7 – Refresh Tokens with Rotation and Reuse Detection

Start Time: 8:36 AM
Completion Time: 9:16 AM
Tasks Completed: Yes

What I Learned:

I learned why we use two tokens: a short access token (15 minutes) and a refresh token (7 days) that gets a new access token without logging in again. I added a RefreshTokens table that stores only the SHA-256 hash of the token, plus refresh and logout endpoints. Every refresh gives a new pair and revokes the old token. If an old token is used again, it means it was stolen, so the whole chain is revoked and a security warning is logged.

Challenges Faced:

At first I did not understand what the task was asking or what "reuse detection" meant. I had to run "dotnet ef migrations add AddRefreshTokens" before the tests would work. The app did not start until I set ASPNETCORE_ENVIRONMENT to Development so the signing key from user-secrets would load. All 58 tests passed, and I also tested login, refresh, reuse, and logout against the running app.
