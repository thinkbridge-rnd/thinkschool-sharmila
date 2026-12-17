using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

// ---------- 1. Create the database and add 10,000 rows ----------
using (var db = new AppDbContext())
{
    db.Database.EnsureDeleted();
    db.Database.EnsureCreated();

    var quotes = Enumerable.Range(1, 10_000)
        .Select(i => new Quote { Text = $"Quote number {i}", Author = $"Author {i % 100}" })
        .ToList();

    db.Quotes.AddRange(quotes);
    db.SaveChanges();
    Console.WriteLine($"Seeded {db.Quotes.Count()} rows.\n");
}

// ---------- 2. Identity resolution demo ----------
using (var db = new AppDbContext())
{
    var a = db.Quotes.First(q => q.Id == 1);
    var b = db.Quotes.First(q => q.Id == 1);
    Console.WriteLine($"Tracked      -> same object? {ReferenceEquals(a, b)}");
    Console.WriteLine($"Tracked      -> entities in change tracker: {db.ChangeTracker.Entries().Count()}");
}

using (var db = new AppDbContext())
{
    var c = db.Quotes.AsNoTracking().First(q => q.Id == 1);
    var d = db.Quotes.AsNoTracking().First(q => q.Id == 1);
    Console.WriteLine($"AsNoTracking -> same object? {ReferenceEquals(c, d)}");
    Console.WriteLine($"AsNoTracking -> entities in change tracker: {db.ChangeTracker.Entries().Count()}\n");
}

// ---------- 3. Measure time and memory on a 10k-row read ----------
Measure("Tracked     ", db => db.Quotes.ToList());
Measure("AsNoTracking", db => db.Quotes.AsNoTracking().ToList());

static void Measure(string name, Func<AppDbContext, List<Quote>> query)
{
    // Warm-up run (not counted), so the first-run startup cost does not affect results
    using (var warmUp = new AppDbContext()) query(warmUp);

    const int runs = 5;
    double totalMs = 0;
    long totalBytes = 0;
    int rowCount = 0;

    for (int i = 0; i < runs; i++)
    {
        using var db = new AppDbContext(); // fresh DbContext every run
        GC.Collect();

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();

        var rows = query(db);

        sw.Stop();
        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        rowCount = rows.Count;
        totalMs += sw.Elapsed.TotalMilliseconds;
        totalBytes += bytesAfter - bytesBefore;
    }

    double avgMs = totalMs / runs;
    double avgMb = totalBytes / (double)runs / (1024 * 1024);
    Console.WriteLine($"{name}: {rowCount} rows, avg {avgMs:F2} ms, avg {avgMb:F2} MB allocated");
}

// ---------- Entity and DbContext ----------
public class Quote
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Author { get; set; } = "";
}

public class AppDbContext : DbContext
{
    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
        => options.UseSqlite("Data Source=tracking-demo.db");
}