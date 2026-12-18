Daily Learning Report – Thinkschool Program

Piece 1 – Find and Fix an N+1 Query with Traces

Start Time: 12:30 PM
Completion Time: 1:50 PM
Tasks Completed: Yes

What I Learned:

I learned how to find a slow endpoint by looking at its trace. The trace showed 31 SQL queries, one for each quote in the collection, which is called an N+1 query. I fixed it by loading all quotes in one query (WHERE Id IN (...)), and the request went from about 1.6 s to about 100 ms.

Challenges Faced:

At first I did not understand why the trace had 63 spans. Each query shows twice (an EF Core span and a SqlClient span). My KQL query also did not show the endpoint name, so I had to join it with the requests table.

Piece 2 – Container Image and Health Check

Start Time: 2:00 PM
Completion Time: 2:30 PM
Tasks Completed: Yes

What I Learned:

I learned how to build a container image of the API with dotnet publish, without writing a Dockerfile. I added a GET /health endpoint that checks the database and returns Healthy (200) or Unhealthy (503).

Challenges Faced:

The secrets are in user-secrets, which are not inside the image, so I passed them to the container as environment variables. Inside the container "localhost" is the container itself, so I used host.docker.internal to reach SQL Server on my PC.

Piece 3 – Azure Container Apps Fundamentals

Start Time: 2:34 PM
Completion Time: 3:05 PM
Tasks Completed: Yes

What I Learned:

I learned how to create a resource group and a Container Apps environment, which holds the apps and gives them shared networking and logging. Each saved version of an app is called a revision. The option --ingress external makes the app public, and --target-port is the port the app runs on.

Challenges Faced:

I had to wait a few minutes for the Azure provider registration to finish before I could create the environment.

Piece 4 – Deploy to Azure with azd

Start Time: 3:10 PM
Completion Time: 4:25 PM
Tasks Completed: Yes

What I Learned:

I learned how to deploy the API to Azure Container Apps with azd up, using Bicep files for the infrastructure. The API now runs on a live URL, and I tested /health and /api/quotes there.

Challenges Faced:

My subscription allows only one Container Apps environment, so I had to reuse the existing one (thinkschool-env). I also had to set the JWT key and SQL password as azd environment values.

Piece 5 – Telemetry from the Deployed App

Start Time: 4:30 PM
Completion Time: 5:40 PM
Tasks Completed: Yes

What I Learned:

I learned how to send telemetry from the app running in Azure to App Insights, by passing the App Insights connection string to the container as a secret environment variable. I wrote a KQL query that shows the number of calls and the p50 and p99 response time for each endpoint, so the slowest endpoints are at the top. I also saved this query as the function EndpointLatency, so it can be run again with one word.

Challenges Faced:

At first nothing reached App Insights, because the deployed container had no connection string. The data takes 2 to 5 minutes to show up, so I had to send traffic with a script and wait before running the query. Requests from my local runs also go to the same App Insights, so I had to tell them apart from the live ones.

Piece 6 – Resilience with Polly

Start Time: 5:45 PM
Completion Time: 6:30 PM
Tasks Completed: Yes

What I Learned:

I learned how to protect a call to another service with Polly, using the Microsoft.Extensions.Http.Resilience package. The only outside call in my API is the Entra ID key download from Microsoft, so I gave it 3 retries with backoff, a circuit breaker and a 10-second timeout. Every retry and every circuit change is logged, so failures are never hidden.

Challenges Faced:

At first I did not know which outside call my API makes, because the JwtBearer handler downloads the Entra keys by itself. I had to give my resilient HttpClient to the Entra scheme as its Backchannel. To see the retries happen, I started the API with a wrong Entra address.

Piece 7 – Smoke Test of the Live API and Week 1 Reflection

Start Time: 6:35 PM
Completion Time: 7:45 PM
Tasks Completed: Yes

What I Learned:

I learned how to write a smoke test script that calls every endpoint of the live API and checks the right status codes (200, 201, 400, 401, 403, 404). I also wrote down what feels fragile in the deployed app, like the slow first call after the app sleeps and collections having no owner check. I prepared my notes for the Week 1 reflection.

Challenges Faced:

A test that passes on my PC does not prove the live app works: the live API had no user to log in with and was still running older code. The first call after the app scales to zero is slow, because the app and the database have to wake up.
