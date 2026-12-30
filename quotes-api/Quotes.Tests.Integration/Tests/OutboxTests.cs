using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Messaging;
using QuotesApi.Models;
using QuotesApi.Time;

namespace Quotes.Tests.Integration.Tests;

/// <summary>Proves that no message is lost when the publish step crashes.</summary>
[Collection(SqlServerCollection.Name)]
public class OutboxTests : IntegrationTestBase
{
    public OutboxTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    [Fact]
    public async Task Crash_BeforeSend_MessageStaysInOutboxAndIsSentLater()
    {
        await SignInAsync(Client, OwnerEmail);
        var quote = await CreateQuoteAsync(Client);
        var publisher = new FakePublisher { CrashBeforeSend = true };

        // The publish step crashes.
        var firstRun = () => CreateRelay(publisher).SendPendingAsync(CancellationToken.None);
        await firstRun.Should().ThrowAsync<InvalidOperationException>();

        // Nothing was sent, but the message is still waiting in the database.
        publisher.Sent.Should().BeEmpty();
        var waiting = await GetOnlyMessageAsync();
        waiting.QuoteId.Should().Be(quote.Id);
        waiting.SentAt.Should().BeNull();

        // The app starts again: a new relay finds the message and sends it.
        publisher.CrashBeforeSend = false;
        await CreateRelay(publisher).SendPendingAsync(CancellationToken.None);

        var sent = publisher.Sent.Should().ContainSingle().Subject;
        sent.EventId.Should().Be(waiting.Id);
        sent.QuoteId.Should().Be(quote.Id);
        (await GetOnlyMessageAsync()).SentAt.Should().Be(Factory.Clock.UtcNow.UtcDateTime);

        // A sent message is not sent again.
        await CreateRelay(publisher).SendPendingAsync(CancellationToken.None);
        publisher.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task Crash_AfterSend_MessageIsSentAgainWithTheSameId()
    {
        await SignInAsync(Client, OwnerEmail);
        await CreateQuoteAsync(Client);
        var publisher = new FakePublisher { CrashAfterSend = true };

        // The message is sent, but the crash comes before SentAt is saved.
        var firstRun = () => CreateRelay(publisher).SendPendingAsync(CancellationToken.None);
        await firstRun.Should().ThrowAsync<InvalidOperationException>();
        (await GetOnlyMessageAsync()).SentAt.Should().BeNull();

        publisher.CrashAfterSend = false;
        await CreateRelay(publisher).SendPendingAsync(CancellationToken.None);

        // Sent twice with one id, so the workers can skip the second one.
        publisher.Sent.Should().HaveCount(2);
        publisher.Sent.Select(e => e.EventId).Distinct().Should().ContainSingle();
        (await GetOnlyMessageAsync()).SentAt.Should().NotBeNull();
    }

    [Fact]
    public async Task OutboxSaveFails_QuoteIsNotSavedEither()
    {
        await SignInAsync(Client, OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Without the table, saving the outbox message must fail.
        await db.Database.ExecuteSqlRawAsync("DROP TABLE OutboxMessages");

        var response = await Client.PostAsJsonAsync("/api/quotes",
            new CreateQuoteRequest("Seneca", "This quote must not be saved."));

        // One transaction: the quote was rolled back too.
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await db.Quotes.CountAsync()).Should().Be(0);
    }

    // A new relay object stands for "the app was started again".
    private OutboxRelay CreateRelay(IQuoteEventPublisher publisher) => new(
        Factory.Services.GetRequiredService<IServiceScopeFactory>(),
        publisher,
        Factory.Services.GetRequiredService<IClock>(),
        NullLogger<OutboxRelay>.Instance);

    private async Task<OutboxMessage> GetOnlyMessageAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        return await db.OutboxMessages.AsNoTracking().SingleAsync();
    }

    /// <summary>Remembers what was sent, and can crash before or after sending.</summary>
    private sealed class FakePublisher : IQuoteEventPublisher
    {
        public bool CrashBeforeSend { get; set; }
        public bool CrashAfterSend { get; set; }
        public List<QuoteCreatedEvent> Sent { get; } = [];

        public Task PublishAsync(QuoteCreatedEvent quoteEvent, CancellationToken ct)
        {
            if (CrashBeforeSend)
                throw new InvalidOperationException("Simulated crash before sending.");

            Sent.Add(quoteEvent);

            if (CrashAfterSend)
                throw new InvalidOperationException("Simulated crash after sending.");

            return Task.CompletedTask;
        }
    }
}
