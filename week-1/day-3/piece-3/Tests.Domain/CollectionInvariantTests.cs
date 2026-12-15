using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

/// <summary>
/// One test per rule (invariant) of the Collection aggregate.
/// Pure C#: no database, no web server, no setup methods. Each test is
/// Arrange (make a collection) -> Act (do one thing) -> Assert (check the result).
/// WithMessage checks that the RIGHT rule stopped us, not some other rule.
/// </summary>
public class CollectionInvariantTests
{
    private static readonly FixedClock Clock = new();

    [Fact]
    public void Empty_name_throws()
    {
        var act = () => new Collection("", "sharmila");

        act.Should().Throw<DomainException>().WithMessage("*between 3 and 80*");
    }

    [Fact]
    public void Name_longer_than_80_characters_throws()
    {
        var act = () => new Collection(new string('a', 81), "sharmila");

        act.Should().Throw<DomainException>().WithMessage("*between 3 and 80*");
    }

    [Fact]
    public void Adding_the_51st_item_throws()
    {
        var collection = new Collection("Morning motivation", "sharmila");
        for (var quoteId = 1; quoteId <= 50; quoteId++) collection.AddItem(quoteId, Clock);

        var act = () => collection.AddItem(51, Clock);

        act.Should().Throw<DomainException>().WithMessage("*more than 50*");
    }

    [Fact]
    public void Adding_the_same_quote_twice_throws()
    {
        var collection = new Collection("Morning motivation", "sharmila");
        collection.AddItem(7, Clock);

        var act = () => collection.AddItem(7, Clock);

        act.Should().Throw<DomainException>().WithMessage("*already in this collection*");
    }

    [Fact]
    public void Removing_a_quote_that_is_not_in_the_collection_throws()
    {
        var collection = new Collection("Morning motivation", "sharmila");

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<DomainException>().WithMessage("*not in this collection*");
    }

    [Fact]
    public void Adding_then_removing_a_quote_leaves_zero_items()
    {
        var collection = new Collection("Morning motivation", "sharmila");

        collection.AddItem(7, Clock);
        collection.RemoveItem(7);

        collection.Items.Should().BeEmpty();
    }
}
