using Ledger.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Data
{
    public class ApplicationDbContext : DbContext
    {
        public DbSet<Account> Accounts { get; set; }
        public DbSet<AccountTransaction> AccountTransactions { get; set; }

        public DbSet<OutboxMessage> OutboxMessages { get; set; }

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<AccountTransaction>()
                .HasIndex(t => t.IdempotencyKey)
                .IsUnique();

            modelBuilder.Entity<Account>()
                .Property<uint>("xmin")
                .HasColumnType("xid")
                .IsRowVersion();

            modelBuilder.Entity<OutboxMessage>()
                .Property(m => m.EventType)
                .HasConversion<string>();

            modelBuilder.Entity<OutboxMessage>()
                .Property(m => m.Payload)
                .HasColumnType("jsonb");

            modelBuilder.Entity<AccountTransaction>()
                .ToTable("Transactions");

        }
    }
}
