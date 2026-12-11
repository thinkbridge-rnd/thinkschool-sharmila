using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace QuotesApi.Tests;

/// <summary>
/// Lets a test run "another request" at the worst possible moment: after the app has read a
/// refresh token, but just before it saves its change. That is how two requests with the same
/// token race in real life, made repeatable instead of depending on luck and timing.
///
/// EF Core calls SavingChangesAsync at the start of every SaveChangesAsync, before it opens
/// the database transaction. The action runs once, then the interceptor does nothing.
/// </summary>
public sealed class RunOnceBeforeSaveInterceptor : SaveChangesInterceptor
{
    private Func<Task>? _action;

    /// <summary>The next SaveChangesAsync in the app (any request) runs this action first.</summary>
    public void RunOnceBeforeNextSave(Func<Task> action) => _action = action;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        // Take the action and clear it in one step, so the SaveChangesAsync calls made
        // BY the action itself do not run it again.
        var action = Interlocked.Exchange(ref _action, null);
        if (action is not null)
            await action();

        return result;
    }

    /// <summary>Adds the interceptor to every QuotesDbContext the test app creates.</summary>
    public static void AddTo(IWebHostBuilder builder, RunOnceBeforeSaveInterceptor interceptor) =>
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<QuotesDbContext>((_, options) => options.AddInterceptors(interceptor)));
}
