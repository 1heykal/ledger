using Ledger.Data;
using Ledger.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Domain
{
    public class OutboxDispatcher : BackgroundService
    {
        private readonly IServiceScopeFactory _serviceScopeFactory;
        private readonly ILogger<OutboxDispatcher> _logger;

        private readonly IMessagePublisher _messagePublisher;

        private readonly int _delayInterval = 1000;

        public OutboxDispatcher(IServiceScopeFactory serviceScopeFactory, ILogger<OutboxDispatcher> logger, IMessagePublisher messagePublisher)
        {
            _serviceScopeFactory = serviceScopeFactory;
            _logger = logger;
            _messagePublisher = messagePublisher;
        }
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await DispatchPendingMesseagesAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Otubox dispatch cycle failed; will retry.");
                }

                await Task.Delay(_delayInterval, stoppingToken);
            }
        }

        private async Task DispatchPendingMesseagesAsync(CancellationToken stoppingToken)
        {

            using (var scope = _serviceScopeFactory.CreateScope())
            {
                var dbcontext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var now = DateTime.UtcNow;
                var nextAttemptAt = now.AddMinutes(1);

                var messages = await dbcontext.OutboxMessages
                    .FromSqlInterpolated($"""
                    with candidates as (
                        select "Id"
                        from "OutboxMessages"
                        where "PublishedAt" is null
                            and ("NextAttemptAt" is null or "NextAttemptAt" < {now})
                        order by "CreatedAt"
                        for update skip locked
                        limit 100
                        )
                        update "OutboxMessages" as outbox
                        set "NextAttemptAt" = {nextAttemptAt}
                        from candidates
                        where outbox."Id" = candidates."Id"
                        returning outbox.*;                     
                    """)
                    .ToListAsync(stoppingToken);

                foreach (var message in messages)
                {
                    // try publish
                    var published = false;
                    try
                    {
                        // the call to the broker,returns true if broker accepts, false otherwise.
                        published = await _messagePublisher.PublishAsync(message, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        if (stoppingToken.IsCancellationRequested)
                        {
                            throw;
                        }

                        _logger.LogError(ex, "Failed to publish outbox message {MessageId}; ({EventType}); retry count is now {RetryCount}",
                            message.Id,
                            message.EventType,
                            message.RetryCount + 1);

                        ScheduleRetry(message);
                        continue;
                    }

                    if (published)
                    {
                        message.PublishedAt = DateTime.UtcNow;
                        message.NextAttemptAt = null;
                    }
                    else
                    {
                        ScheduleRetry(message);
                    }

                }

                await dbcontext.SaveChangesAsync(stoppingToken);
            }

        }

        public static void ScheduleRetry(OutboxMessage message)
        {
            message.RetryCount += 1;

            var maxDelaySeconds = Math.Min(300, Math.Pow(2, Math.Min(message.RetryCount, 9)));

            var delaySeconds = Random.Shared.NextDouble() * maxDelaySeconds;

            message.NextAttemptAt = DateTime.UtcNow.AddSeconds(delaySeconds);
        }
    }
}
