using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Middleware;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

[Collection(SqlServerCollection.Name)]
public class CancellationTests
{
    private readonly SqlServerFixture _sqlServer;

    public CancellationTests(SqlServerFixture sqlServer)
    {
        _sqlServer = sqlServer;
    }

    // The exercise: call a Collection endpoint, cancel in the middle of the request,
    // and check the API stopped working on it (499 and the work never finished).
    [Fact]
    public async Task Cancelling_GET_collection_mid_request_stops_the_work_and_returns_499()
    {
        var slowRepo = new SlowCollectionRepository();
        var statusRecorder = new StatusCodeRecorder();
        var connectionString = _sqlServer.CreateDatabaseConnectionString();

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                // Use a throwaway database on the test SQL Server container,
                // and a random test signing key (the app refuses to start without one).
                AuthTestApp.UseTestSettings(builder, connectionString);

                builder.ConfigureServices(services =>
                {
                    // Swap the real repository for a slow one, so the request is
                    // guaranteed to still be running when we cancel.
                    services.RemoveAll<ICollectionRepository>();
                    services.AddSingleton<ICollectionRepository>(slowRepo);

                    // Remember the final status code the server chose (the client never sees it,
                    // because it already hung up).
                    services.AddSingleton<IStartupFilter>(new RecordStatusCodeStartupFilter(statusRecorder));
                });
            });

            using var client = factory.CreateClient();
            using var cts = new CancellationTokenSource();

            // 1. Start the request, but don't wait for it yet.
            var requestTask = client.GetAsync("/api/collections/1", cts.Token);

            // 2. Wait until the request has reached the repository (it's now "mid-request").
            await slowRepo.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // 3. The client gives up, like a user closing the browser tab.
            cts.Cancel();

            // The client gets no response, only an exception, because it cancelled.
            var clientError = await Record.ExceptionAsync(() => requestTask);
            Assert.NotNull(clientError);

            // 4. On the server: the request ended with 499...
            var serverStatus = await statusRecorder.StatusCode.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(499, serverStatus);

            // ...and the "database work" was stopped, not finished.
            Assert.True(slowRepo.WasCancelled);
            Assert.False(slowRepo.Completed);
        }
        finally
        {
            await _sqlServer.DropDatabaseAsync(connectionString);
        }
    }

    // Smaller tests of the middleware on its own: no server, no HTTP.

    [Fact]
    public async Task Middleware_returns_499_when_the_client_cancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel(); // the client has gone

        var context = new DefaultHttpContext { RequestAborted = cts.Token };
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(cts.Token),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(499, context.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_returns_500_when_something_was_cancelled_but_the_client_is_still_here()
    {
        // Something inside the app was cancelled (e.g. our own timeout),
        // but the client did NOT leave. That is a server problem, not a 499.
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
    }

    /// <summary>
    /// A fake repository whose GetById takes 30 seconds, like a very slow database.
    /// Task.Delay respects the token, exactly like EF Core's FirstOrDefaultAsync does.
    /// </summary>
    private sealed class SlowCollectionRepository : ICollectionRepository
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public volatile bool WasCancelled;
        public volatile bool Completed;

        public async Task<Collection?> GetById(int id, CancellationToken ct)
        {
            Started.TrySetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;
                throw; // let it travel up to the middleware, like a real cancelled query
            }

            Completed = true;
            return null;
        }

        public Task Add(Collection collection, CancellationToken ct) => throw new NotSupportedException();
        public Task Update(Collection collection, CancellationToken ct) => throw new NotSupportedException();
        public Task Delete(Collection collection, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StatusCodeRecorder
    {
        public TaskCompletionSource<int> StatusCode { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>
    /// Adds a tiny middleware at the very start of the pipeline (outside ExceptionHandlingMiddleware)
    /// that records the status code once everything else has finished.
    /// </summary>
    private sealed class RecordStatusCodeStartupFilter : IStartupFilter
    {
        private readonly StatusCodeRecorder _recorder;

        public RecordStatusCodeStartupFilter(StatusCodeRecorder recorder) => _recorder = recorder;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(context);
                }
                finally
                {
                    _recorder.StatusCode.TrySetResult(context.Response.StatusCode);
                }
            });
            next(app);
        };
    }
}
