using Microsoft.Extensions.Caching.Hybrid;

namespace QuotesApi.Caching;

/// <summary>
/// The cache names for the quote list (GET /api/quotes), kept in one place so the code that
/// saves the list and the code that clears it always use the same ones.
/// </summary>
public static class QuoteCache
{
    // Every cached page of the list has this tag, so one call can clear all pages.
    public const string ListTag = "quotes";

    // Each page has its own key, because each page holds different quotes.
    public static string ListKey(int page, int size) => $"quotes:page:{page}:size:{size}";

    /// <summary>
    /// Clears every cached page of the list. Call it after the database change is saved.
    /// </summary>
    public static async Task ClearQuoteListAsync(this HybridCache cache, ILogger logger)
    {
        try
        {
            // CancellationToken.None: the change is already saved, so the cache must be
            // cleared even if the client has disconnected.
            await cache.RemoveByTagAsync(ListTag, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Redis may be down. The change is already saved, so the request must not fail.
            // The old list disappears by itself when its cache time is over.
            logger.LogWarning(ex, "Could not clear the cached quote list");
        }
    }
}
