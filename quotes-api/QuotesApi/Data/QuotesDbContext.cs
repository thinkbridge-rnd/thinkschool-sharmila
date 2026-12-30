using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class QuotesDbContext : DbContext
{
    public QuotesDbContext(DbContextOptions<QuotesDbContext> options)
        : base(options) { }

    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Email)
                .IsRequired()
                .HasMaxLength(User.MaxEmailLength);

            // One account per email. Emails are stored lower-case (User.NormalizeEmail),
            // so this also catches "A@x.com" vs "a@x.com".
            entity.HasIndex(u => u.Email).IsUnique();

            // A BCrypt hash is always 60 characters.
            entity.Property(u => u.PasswordHash)
                .IsRequired()
                .HasMaxLength(60);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Token)
                .IsRequired()
                .HasMaxLength(RefreshToken.TokenHashLength);

            // We look tokens up by their hash on every refresh, and two tokens must never share one.
            entity.HasIndex(t => t.Token).IsUnique();

            entity.Property(t => t.ReplacedByToken)
                .HasMaxLength(RefreshToken.TokenHashLength);

            // Concurrency check: the UPDATE that revokes a token only succeeds if RevokedAt is
            // still what we read (null). If two requests use the same token at the same moment,
            // only the first one wins; the second gets DbUpdateConcurrencyException.
            entity.Property(t => t.RevokedAt)
                .IsConcurrencyToken();

            // Every token belongs to a user. If the user is deleted, their tokens go too.
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Quote>(entity =>
        {
            entity.HasKey(q => q.Id);

            // Every query on Quotes gets "WHERE IsDeleted = 0" added automatically,
            // so a soft-deleted quote is invisible to GET, the list, and the
            // "does this quote exist?" check when adding to a collection.
            entity.HasQueryFilter(q => !q.IsDeleted);

            // Nullable: quotes created before this piece have no owner.
            entity.Property(q => q.OwnerId)
                .HasMaxLength(Quote.MaxOwnerIdLength);

            // New quotes always set CreatedAt in the constructor. The database default is only
            // used for rows that already existed when the column was added, so they get the
            // migration time instead of 0001-01-01.
                        entity.Property(q => q.CreatedAt)
                .HasDefaultValueSql("SYSUTCDATETIME()");

            // Author is limited to 200 characters by Quote.Create. It was nvarchar(max), which
            // SQL Server cannot use as an index key, so it gets a real length here.
            entity.Property(q => q.Author)
                .IsRequired()
                .HasMaxLength(Quote.MaxAuthorLength);

            // Finds one author's quotes without scanning the table, already sorted by CreatedAt.
            // Filtered to IsDeleted = 0 because the query filter always adds that condition.
            // INCLUDE Text: the latest quote's text is read from the index, no Key Lookup.
            entity.HasIndex(q => new { q.Author, q.CreatedAt })
                .HasDatabaseName("IX_Quotes_Author_CreatedAt")
                .HasFilter("[IsDeleted] = 0")
                .IncludeProperties(q => q.Text);
        
        });

        modelBuilder.Entity<ProcessedMessage>(entity =>
        {
            // The idempotency key. The database refuses the same message twice for one subscription,
            // even if two workers try at the same moment.
            entity.HasKey(m => new { m.MessageId, m.Subscription });
            entity.Property(m => m.MessageId).HasMaxLength(ProcessedMessage.MaxMessageIdLength);
            entity.Property(m => m.Subscription).HasMaxLength(ProcessedMessage.MaxSubscriptionLength);
        });

        modelBuilder.Entity<AuditEntry>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Action).IsRequired().HasMaxLength(AuditEntry.MaxActionLength);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Type).IsRequired().HasMaxLength(OutboxMessage.MaxTypeLength);
            entity.Property(m => m.Author).IsRequired().HasMaxLength(Quote.MaxAuthorLength);

            // Each outbox message belongs to one quote.
            entity.HasOne(m => m.Quote)
                .WithMany()
                .HasForeignKey(m => m.QuoteId);

            // Helps the relay find unsent messages quickly.
            entity.HasIndex(m => m.CreatedAt)
                .HasFilter("[SentAt] IS NULL");
        });

        modelBuilder.Entity<Collection>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(80);

            entity.Property(c => c.OwnerId)
                .IsRequired();

            entity.OwnsMany(c => c.Items, items =>
            {
                items.WithOwner().HasForeignKey("CollectionId");
                items.Property<int>("Id");
                items.HasKey("Id");
                items.Property(i => i.QuoteId).IsRequired();
                items.Property(i => i.AddedAt).IsRequired();

                // Safety net in the database: even if two requests race past the
                // aggregate's duplicate check at the same moment, the DB refuses
                // a second row with the same (CollectionId, QuoteId).
                items.HasIndex("CollectionId", nameof(CollectionItem.QuoteId)).IsUnique();
            });

            entity.Navigation(c => c.Items).UsePropertyAccessMode(
                PropertyAccessMode.Field);
        });
    }
}