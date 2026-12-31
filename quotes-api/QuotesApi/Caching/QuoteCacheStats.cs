namespace QuotesApi.Caching;

/// <summary>
/// Counts list requests and database loads, to measure the hit rate.
/// Singleton: one set of numbers for the whole app. They start again from 0 when the app restarts.
/// </summary>
public sealed class QuoteCacheStats
{
    private long _requests;
    private long _dbLoads;

    // Interlocked: many requests add 1 at the same time, and no count may be lost.
    public void CountRequest() => Interlocked.Increment(ref _requests);

    public void CountDbLoad() => Interlocked.Increment(ref _dbLoads);

    public QuoteCacheStatsSnapshot Read()
    {
        var requests = Interlocked.Read(ref _requests);
        var dbLoads = Interlocked.Read(ref _dbLoads);

        // A request is a hit when it did not need its own database load.
        var hitRate = requests == 0 ? 0 : 100.0 * (requests - dbLoads) / requests;

        return new QuoteCacheStatsSnapshot(requests, dbLoads, Math.Round(hitRate, 2));
    }
}

public sealed record QuoteCacheStatsSnapshot(long Requests, long DbLoads, double HitRatePercent);
