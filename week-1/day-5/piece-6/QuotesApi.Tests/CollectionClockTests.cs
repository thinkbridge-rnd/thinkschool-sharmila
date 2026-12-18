using QuotesApi.Models;

namespace QuotesApi.Tests;

public class CollectionClockTests
{
    private static readonly DateTimeOffset FixedTime =
        new(2026, 12, 8, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void AddItem_stamps_AddedAt_with_the_time_from_the_clock()
    {
        var clock = new FakeClock(FixedTime);
        var collection = new Collection("Morning motivation", "sharmila");

        collection.AddItem(3, clock);

        // With DateTime.UtcNow we could never write this exact assertion,
        // because the real time is different on every run.
        var item = Assert.Single(collection.Items);
        Assert.Equal(3, item.QuoteId);
        Assert.Equal(FixedTime.UtcDateTime, item.AddedAt);
    }

    [Fact]
    public void Items_added_later_get_the_later_time()
    {
        var clock = new FakeClock(FixedTime);
        var collection = new Collection("Morning motivation", "sharmila");

        collection.AddItem(1, clock);
        clock.Advance(TimeSpan.FromMinutes(5));
        collection.AddItem(2, clock);

        var items = collection.Items.ToList();
        Assert.Equal(FixedTime.UtcDateTime, items[0].AddedAt);
        Assert.Equal(FixedTime.AddMinutes(5).UtcDateTime, items[1].AddedAt);
    }

    [Fact]
    public void AddItem_without_a_clock_throws()
    {
        var collection = new Collection("Morning motivation", "sharmila");

        Assert.Throws<ArgumentNullException>(() => collection.AddItem(3, null!));
    }
}
