using Ledger.EventConsumer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Tests
{
    [Collection(Options.PostgresCollection)]
    public class TransactionEventProcessorTests
    {
        private readonly PostgresFixture _fixture;

        public TransactionEventProcessorTests(PostgresFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task ProcessAsync_WhenMessageIdIsRepeated_StoresOneEvent()
        {
            var messageId = Guid.NewGuid();

            var payload = new TransactionEventPayload
            {
                TransactionId = Guid.NewGuid(),
                AccountId = Guid.NewGuid(),
                Amount = 25m,
                OccurredAt = DateTime.UtcNow,
                Reason = "Test"
            };

            await ProcessOneAsync(messageId, payload);
            await ProcessOneAsync(messageId, payload);

            await using var db = CreateDbContext();
            var count = await db.ProcessedTransactionEvents.CountAsync(e => e.MessageId == messageId);

            Assert.Equal(1, count);
        }

        private async Task ProcessOneAsync(Guid messageId, TransactionEventPayload payload)
        {
            await using var db = CreateDbContext();

            var processor = new TransactionEventProcessor(db, NullLogger<TransactionEventProcessor>.Instance);

            await processor.ProcessAsync(messageId, payload, CancellationToken.None);
        }

        private LedgerEventConsumingDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<LedgerEventConsumingDbContext>()
                .UseNpgsql(_fixture.ConsumerConnectionString)
                .Options;

            return new LedgerEventConsumingDbContext(options);
        }

    }
}
