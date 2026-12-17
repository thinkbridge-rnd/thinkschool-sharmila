using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

// ---------- Setup: create the database and add 1,000 rows (SQL logging off) ----------
using (var db = new AppDbContext(logSql: false))
{
    db.Database.EnsureDeleted();
    db.Database.EnsureCreated();

    var quotes = Enumerable.Range(1, 1_000)
        .Select(i => new Quote
        {
            Text = $"Quote number {i}",
            Author = $"Author {i % 100}",
            Category = i % 2 == 0 ? "Life" : "Work",
            CreatedAt = DateTime.UtcNow.AddDays(-i),
            Notes = new string('x', 500) // a large column the list screen does not need
        })
        .ToList();

    db.Quotes.AddRange(quotes);
    db.SaveChanges();
}

var author = "Author 7";

// ---------- 1. BEFORE: the query takes whole entities ----------
Console.WriteLine("===== 1. BEFORE: whole entities (all columns) =====");
using (var db = new AppDbContext(logSql: true))
{
    var entities = db.Quotes
        .Where(q => q.Author == author)
        .ToList();

    var result = entities
        .Select(q => new QuoteListDto { Id = q.Id, Text = q.Text, Author = q.Author })
        .ToList();

    Console.WriteLine($"Rows returned: {result.Count}\n");
}

// ---------- 2. AFTER: projection into a DTO (only needed columns) ----------
Console.WriteLine("===== 2. AFTER: Select into DTO (only needed columns) =====");
using (var db = new AppDbContext(logSql: true))
{
    var result = db.Quotes
        .Where(q => q.Author == author)
        .Select(q => new QuoteListDto { Id = q.Id, Text = q.Text, Author = q.Author })
        .ToList();

    Console.WriteLine($"Rows returned: {result.Count}\n");
}

// ---------- 3a. MISTAKE: accidental client-side evaluation ----------
Console.WriteLine("===== 3a. MISTAKE: ToList() before Where (filter runs in C#, not in SQL) =====");
using (var db = new AppDbContext(logSql: true))
{
    var allRows = db.Quotes.ToList();                              // loads ALL rows from the database
    var result = allRows.Where(q => q.Author == author).ToList(); // filters in memory

    Console.WriteLine($"Rows loaded from DB: {allRows.Count}, rows actually needed: {result.Count}\n");
}

// ---------- 3b. EF refuses a C# method it cannot translate to SQL ----------
Console.WriteLine("===== 3b. EF cannot translate a custom C# method inside Where =====");
using (var db = new AppDbContext(logSql: true))
{
    try
    {
        var result = db.Quotes
            .Where(q => TextHelpers.IsShort(q.Text))
            .ToList();
    }
    catch (InvalidOperationException ex)
    {
        Console.WriteLine("Error: " + ex.Message + "\n");
    }
}

// ---------- 3c. FIXED: filter written so EF turns it into SQL ----------
Console.WriteLine("===== 3c. FIXED: filter and projection both run in SQL =====");
using (var db = new AppDbContext(logSql: true))
{
    var result = db.Quotes
        .Where(q => q.Author == author && q.Text.Length < 16)
        .Select(q => new QuoteListDto { Id = q.Id, Text = q.Text, Author = q.Author })
        .ToList();

    Console.WriteLine($"Rows returned: {result.Count}\n");
}

// ---------- Entity, DTO, helper and DbContext ----------
public class Quote
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Author { get; set; } = "";
    public string Category { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Notes { get; set; } = "";
}

public class QuoteListDto
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Author { get; set; } = "";
}

public static class TextHelpers
{
    // A normal C# method: EF Core does not know how to turn this into SQL
    public static bool IsShort(string text) => text.Length < 16;
}

public class AppDbContext : DbContext
{
    // Treat the app as Development unless DOTNET_ENVIRONMENT says otherwise
    private static readonly bool IsDevelopment =
        (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Development") == "Development";

    private readonly bool _logSql;

    public AppDbContext(bool logSql)
    {
        _logSql = logSql;
    }

    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=projection-demo.db");

        // Log the generated SQL only in Development, never in Production
        if (_logSql && IsDevelopment)
        {
            options
                .LogTo(Console.WriteLine, new[] { DbLoggerCategory.Database.Command.Name }, LogLevel.Information)
                .EnableSensitiveDataLogging();
        }
    }
}