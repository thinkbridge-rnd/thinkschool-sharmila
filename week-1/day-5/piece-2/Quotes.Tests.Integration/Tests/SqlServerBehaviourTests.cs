using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Auth;
using QuotesApi.Data;
using QuotesApi.Models;

namespace Quotes.Tests.Integration.Tests;

/// <summary>
/// Behaviour that belongs to SQL Server itself, not to our C# code. The old in-memory SQLite
/// tests could never check these, because SQLite behaves differently:
///   1. Collation: SQL Server compares text case-insensitively by default; SQLite does not.
///   2. Date/time precision: the column type decides how many digits of a time are kept.
///   3. Two requests changing the same row at the same moment.
/// If someone changes a column type or the database settings, these tests fail before deploy.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SqlServerBehaviourTests : IntegrationTestBase
{
    public SqlServerBehaviourTests(SqlServerFixture sqlServer) : base(sqlServer) { }

    // ---------- 1. Collation ----------

    [Fact]
    public async Task Collation_EmailLookup_IgnoresUpperAndLowerCase()
    {
        // Arrange: User.Create stores the email lower-case.
        await SeedUserAsync(OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act: the WHERE clause runs inside SQL Server, with an upper-case value.
        var found = await db.Users.CountAsync(u => u.Email == OwnerEmail.ToUpperInvariant());

        // Assert: SQL Server's default collation (..._CI_AS, "Case Insensitive") finds the row.
        // On SQLite the same query finds nothing, so code tested only on SQLite can behave
        // differently in production.
        found.Should().Be(1);
    }

    [Fact]
    public async Task Collation_UniqueEmailIndex_RejectsTheSameEmailInOtherCase()
    {
        // Arrange
        await SeedUserAsync(OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        // Act: skip User.Create (which lower-cases) and insert an upper-case copy straight in SQL.
        var upperCaseEmail = OwnerEmail.ToUpperInvariant();
        var hash = Passwords.Hash(Password);
        var insert = () => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Users (Email, PasswordHash) VALUES ({upperCaseEmail}, {hash})");

        // Assert: the unique index also ignores case, so SQL Server refuses the second row.
        // 2601 = "Cannot insert duplicate key row ... with unique index".
        await insert.Should().ThrowAsync<SqlException>().Where(e => e.Number == 2601);
    }

    // ---------- 2. Date/time precision ----------

    [Fact]
    public async Task DateTimePrecision_RefreshTokenExpiry_IsStoredToTheTick()
    {
        // Arrange: a time with 7 digits after the second (100-nanosecond "ticks").
        // An old SQL Server "datetime" column would round this to about 3 milliseconds.
        var userId = await SeedUserAndGetIdAsync();
        var expiresAt = new DateTimeOffset(2026, 12, 17, 10, 30, 15, TimeSpan.Zero).AddTicks(1234567);
        var tokenHash = new string('a', RefreshToken.TokenHashLength);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            db.RefreshTokens.Add(RefreshToken.Create(tokenHash, userId, expiresAt));
            await db.SaveChangesAsync();
        }

        // Act: read it back with a NEW DbContext, so the value really comes from SQL Server.
        using var readScope = Factory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var stored = await readDb.RefreshTokens.AsNoTracking().SingleAsync(t => t.Token == tokenHash);
        var columnType = await ColumnTypeAsync(readDb, "RefreshTokens", "ExpiresAt");

        // Assert: datetimeoffset keeps every tick, so expiry checks compare exactly what we saved.
        columnType.Should().Be("datetimeoffset");
        stored.ExpiresAt.Should().Be(expiresAt);
    }

    // ---------- 3. Two requests at the same moment ----------

    [Fact]
    public async Task Concurrency_TwoRequestsRevokeTheSameToken_OnlyTheFirstWins()
    {
        // Arrange: one refresh token in the database.
        var userId = await SeedUserAndGetIdAsync();
        var tokenHash = new string('b', RefreshToken.TokenHashLength);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            db.RefreshTokens.Add(RefreshToken.Create(tokenHash, userId, Factory.Clock.UtcNow.AddDays(7)));
            await db.SaveChangesAsync();
        }

        // Two "requests" (two scopes = two DbContexts) both read the token while it is still active.
        using var scopeA = Factory.Services.CreateScope();
        using var scopeB = Factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var tokenA = await dbA.RefreshTokens.SingleAsync(t => t.Token == tokenHash);
        var tokenB = await dbB.RefreshTokens.SingleAsync(t => t.Token == tokenHash);

        // Act: both revoke it. RevokedAt is a concurrency token, so EF sends
        // "UPDATE ... WHERE Id = @id AND RevokedAt IS NULL" and checks how many rows changed.
        tokenA.Revoke(Factory.Clock.UtcNow);
        tokenB.Revoke(Factory.Clock.UtcNow);

        await dbA.SaveChangesAsync();
        var secondSave = () => dbB.SaveChangesAsync();

        // Assert: SQL Server changed 0 rows for the second UPDATE, so EF throws.
        // RefreshTokenService catches exactly this exception to detect a token used twice.
        await secondSave.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }

    // ---------- Helpers ----------

    private async Task<int> SeedUserAndGetIdAsync()
    {
        await SeedUserAsync(OwnerEmail);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        return await db.Users.Where(u => u.Email == OwnerEmail).Select(u => u.Id).SingleAsync();
    }

    /// <summary>Asks SQL Server for the real type of a column, e.g. "datetimeoffset".</summary>
    private static Task<string> ColumnTypeAsync(QuotesDbContext db, string table, string column) =>
        db.Database
            .SqlQuery<string>(
                $"SELECT DATA_TYPE AS Value FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = {table} AND COLUMN_NAME = {column}")
            .SingleAsync();
}
