Piece 1 – Profile a Slow Endpoint

Start Time: 11:30 AM
Completion Time: 3:00 PM
Tasks Completed: Yes

What I Learned:

I made an endpoint slow on purpose, GET /api/authors/summary-slow. It gets all authors and then runs one more query for each author in a loop. This is called N+1. One request sent 516 queries to the database.

I learned how to measure speed with bombardier. p50 is the normal time and p99 is the worst time. My endpoint had p50 = 50.79 s and p99 = about 55 s with only 2 users.

I learned how to see the SQL that EF Core sends by turning on the SQL log, and how to read an execution plan in SSMS. The plan showed a Clustered Index Scan, which means SQL Server read all 50,000 rows to find only 100 rows for one author, because there is no index on Author.

Challenges Faced:

I downloaded the wrong bombardier file first (the Mac version), so it did not run on Windows. My first load tests with 50 users and 10 users did not finish, all requests timed out, so I had to test with 2 users. The SQL log was too long to see in the window, so I saved it to a file.

Piece 2 – Drop p99 by 10x

Start Time: 3:15 PM
Completion Time: 4:30 PM
Tasks Completed: Yes

What I Learned:

I fixed the N+1 by writing one LINQ query with GroupBy. Now SQL Server does the grouping in one query instead of 516 queries. I used a projection and not Include, because Author is a column and not a separate table.

I learned that a column with nvarchar(max) cannot be used in an index. So I changed Author to nvarchar(200) and added an index on Author and CreatedAt.

After the fix, p99 went from about 55 s to 0.70 s, which is about 79 times faster. With 50 users, before 0 requests passed, and after 1,443 requests passed. The new plan uses my new index and has no Sort.

Challenges Faced:

At first I did not understand why the database showed no Missing Index hint. The reason was the nvarchar(max) column. Git could not delete a folder when I switched to main, because the folder was open in another program. I also found that the real number of authors was 515, not 516, because my first count also counted deleted quotes.
