using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Unit tests for QuoteOwnerHandler ("you may only delete your own quote").
/// The handler asks IQuoteRepository for the quote, so each test gives it a fake repository
/// made with NSubstitute that returns exactly the quote the test needs. No database.
/// HandleRequirementAsync is protected, so the tests call the public HandleAsync, which runs it.
/// </summary>
public class QuoteOwnerHandlerTests
{
    [Fact]
    public async Task HandleAsync_CallerOwnsQuote_Succeeds()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:1").Value!;
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(quote);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_CallerDoesNotOwnQuote_DoesNotSucceed()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "local:2").Value!;
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(quote);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert: not succeeded -> the policy fails -> 403.
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_EntraUserOwnsQuote_Succeeds()
    {
        // Arrange
        var quote = Quote.Create("Knuth", "Some text", "entra:aaaa-bbbb").Value!;
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(quote);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", "aaaa-bbbb")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_QuoteDoesNotExist_SucceedsSoEndpointCanReturn404()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns((Quote?)null);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_UserWithoutIdClaims_DoesNotSucceedOrQueryRepository()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task HandleAsync_RouteIdIsNotANumber_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "abc";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task HandleAsync_ResourceIsNotHttpContext_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, resource: "not an HttpContext");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_RouteHasNoId_DoesNotSucceed()
    {
        // The policy is meant for /api/quotes/{id}. If it is ever put on a route without {id},
        // the handler must refuse (fail closed) instead of letting every caller through.
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();   // no "id" route value at all
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }
}
