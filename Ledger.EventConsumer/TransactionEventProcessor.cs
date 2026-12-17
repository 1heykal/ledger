using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Text;

namespace Ledger.EventConsumer
{
    public sealed class TransactionEventProcessor(LedgerEventConsumingDbContext dbContext, ILogger<TransactionEventProcessor> logger)
    {
        public async Task ProcessAsync(Guid messageId, TransactionEventPayload payload, CancellationToken cancellationToken)
        {
            var alreadyProcessed = await dbContext.ProcessedTransactionEvents
          .AnyAsync(e => e.MessageId == messageId, cancellationToken);

            if (alreadyProcessed)
                return;

            dbContext.ProcessedTransactionEvents.Add(new ProcessedTransactionEvent
            {
                MessageId = messageId,
                TransactionId = payload.TransactionId,
                AccountId = payload.AccountId,
                Amount = payload.Amount,
                OccurredAt = payload.OccurredAt,
                Reason = payload.Reason
            });

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                logger.LogInformation("Message {MessageId} was already saved by another delivery", messageId);
            }

        }
    }
}
