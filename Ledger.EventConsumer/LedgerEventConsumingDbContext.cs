using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace Ledger.EventConsumer
{
    public class LedgerEventConsumingDbContext(
        DbContextOptions<LedgerEventConsumingDbContext> options)
        : DbContext(options)
    {
        public DbSet<ProcessedTransactionEvent> ProcessedTransactionEvents => Set<ProcessedTransactionEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<ProcessedTransactionEvent>()
                .HasKey(e => e.MessageId);
        }


    }
}
