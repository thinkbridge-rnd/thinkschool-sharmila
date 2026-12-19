using Dapper;
using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes.Queries;

/// <summary>
/// READ side, Dapper version of GetQuotesQuery: the same page of the quote list,
/// the same read model (QuoteListItem), but with SQL written by hand.
/// It exists so the two versions can be compared (SQL and timing) on the hottest read path.
/// </summary>
public sealed record GetQuotesWithDapperQuery(int Page, int Size) : IRequest<PagedResult<QuoteListItem>>;

/// <summary>
/// Dapper only runs the SQL and maps each row to a QuoteListItem (by column name and order).
/// There is no LINQ translation, no change tracker and no model building on each call.
///
/// What EF Core did for us that we must now do ourselves:
/// - The soft-delete filter: EF adds "IsDeleted = 0" automatically (HasQueryFilter).
///   Dapper does not know about it, so it is written in BOTH queries below.
///   Forgetting it would show deleted quotes.
/// - Table and column names: if a migration renames one, this SQL breaks at runtime,
///   not at compile time.
/// </summary>
public sealed class GetQuotesWithDapperHandler
    : IRequestHandler<GetQuotesWithDapperQuery, PagedResult<QuoteListItem>>
{
    // Two SELECTs in one command, so both answers come back in ONE round trip to SQL Server
    // (EF Core sends the count and the page as two separate commands).
    //
    // SavedInCollections counts rows in CollectionItem. That is the same as counting collections,
    // because the unique index on (CollectionId, QuoteId) allows a quote only once per collection.
    // So no join to the Collections table is needed.
    private const string Sql = """
        SELECT COUNT(*)
        FROM Quotes
        WHERE IsDeleted = 0;

        SELECT q.Id,
               q.Author,
               q.Text,
               q.CreatedAt,
               (SELECT COUNT(*) FROM CollectionItem i WHERE i.QuoteId = q.Id) AS SavedInCollections
        FROM Quotes q
        WHERE q.IsDeleted = 0
        ORDER BY q.Id
        OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
        """;

    private readonly QuotesDbContext _db;

    public GetQuotesWithDapperHandler(QuotesDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<QuoteListItem>> Handle(GetQuotesWithDapperQuery query, CancellationToken ct)
    {
        // The same SQL Server connection EF Core uses (same connection string, same pool).
        // Dapper opens it if it is closed and closes it again when the reader is done.
        var connection = _db.Database.GetDbConnection();

        // Parameters (@Offset, @Size), never string concatenation, so there is no SQL injection
        // and SQL Server can reuse the same plan for every page.
        var command = new CommandDefinition(
            Sql,
            new { Offset = (query.Page - 1) * query.Size, Size = query.Size },
            cancellationToken: ct);

        using var results = await connection.QueryMultipleAsync(command);

        var totalCount = await results.ReadSingleAsync<int>();
        var items = (await results.ReadAsync<QuoteListItem>()).ToList();

        return new PagedResult<QuoteListItem>(items, query.Page, query.Size, totalCount);
    }
}
