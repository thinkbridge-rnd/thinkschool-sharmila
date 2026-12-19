Piece 1 – Read Models + CQRS-lite

Start Time: 8:10 AM
Completion Time: 10:40 AM
Tasks Completed: Yes

What I Learned:

Reads and writes need different shapes, so I split Quotes into commands (create, delete) and queries (list, details).
The write side still uses the Quote model and its rules, and the read side reads straight from the database into a DTO for the screen.
My read models also show the quote's collections (a count in the list, the names in the details), all in one query.
I used MediatR 12.5.0, so the endpoints only call sender.Send(...) and MediatR finds the right handler.

Challenges Faced:

At first I did not understand what "read model" and "write model" mean.
I was worried that changing Quote would break collections, but it did not, because I kept the repository methods they use.
The task asks for one feature, so I applied MediatR only to Quotes and not to collections.

Piece 2 – When to reach for Dapper

Start Time: 11:10 AM
Completion Time: 12:25 PM
Tasks Completed: Yes

What I Learned:

EF Core writes the SQL for me, but with Dapper I write the SQL myself and Dapper only maps the rows to C# objects.
I made a Dapper version of the quote list (GET /api/quotes/dapper) that returns the same data as the EF Core version.
Dapper does not add the IsDeleted = 0 filter like EF Core does, so I had to write it myself.
In the load test Dapper was about 5x faster (p99 628 ms vs 2.82 s), and I think my simpler SQL helped a lot.

Challenges Faced:

The app could not find the connection string until I set ASPNETCORE_ENVIRONMENT=Development.
My first load test with 50 users timed out, so I used 10 users and a longer timeout.
SSMS could not connect at first (error 10054), so I had to check that the SQL Server container was running.
