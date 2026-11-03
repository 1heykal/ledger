using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace Ledger.EventConsumer;

public class Worker(
    ILogger<Worker> logger,
    IOptions<RabbitMqOptions> options,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;

        var factory = new ConnectionFactory
        {
            HostName = settings.Host,
            Port = settings.Port,
            UserName = settings.Username,
            Password = settings.Password,
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);

        var channelOptions = new CreateChannelOptions
            (
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true
            );

        await using var channel = await connection.CreateChannelAsync(channelOptions, stoppingToken);

        await channel.QueueDeclareAsync(
            queue: settings.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: settings.RetryQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-message-ttl"] = settings.RetryDelayMilliseconds,
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = settings.Queue
            },
            cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: settings.DeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            try
            {
                var payload = JsonSerializer.Deserialize<TransactionEventPayload>(eventArgs.Body.Span)
                ?? throw new JsonException("The event payload was empty");

                var messageId = Guid.Parse(eventArgs.BasicProperties.MessageId!);

                await using var scope = scopeFactory.CreateAsyncScope();

                var dbContext = scope.ServiceProvider.GetRequiredService<LedgerEventConsumingDbContext>();

                var alreadyProcessed = await dbContext.ProcessedTransactionEvents
                .AnyAsync(e => e.MessageId == messageId, stoppingToken);

                if (!alreadyProcessed)
                {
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
                        await dbContext.SaveChangesAsync(stoppingToken);
                    }
                    catch (DbUpdateException ex) when (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
                    {
                        logger.LogInformation("Message {MessageId} was already saved by another delivery", messageId);
                    }
                }


                logger.LogInformation(
                    "Received {EventType} message {MessageId}: transaction {TransactionId}, account {AccountId}, amount {Amount}, reason {Reason}",
                     eventArgs.BasicProperties.Type,
                     eventArgs.BasicProperties.MessageId,
                     payload.TransactionId,
                     payload.AccountId,
                     payload.Amount,
                     payload.Reason);

            }
            catch (OperationCanceledException ex) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {


                var failedAttempts = GetRejectedCount(eventArgs.BasicProperties, settings.Queue) + 1;

                if (failedAttempts >= settings.MaxRetryAttempts)
                {
                    var properities = new BasicProperties(eventArgs.BasicProperties);
                    try
                    {
                        await channel.BasicPublishAsync(
                            exchange: string.Empty,
                            routingKey: settings.DeadLetterQueue,
                            mandatory: true,
                            basicProperties: properities,
                            body: eventArgs.Body,
                            cancellationToken: stoppingToken);

                        logger.LogError(
                            ex,
                            "Message {MessageId} reached the attempt limit ({FailedAttempts}) and was sent to {DeadLetterQueue}.",
                            eventArgs.BasicProperties.MessageId,
                            failedAttempts,
                            settings.DeadLetterQueue
                            );

                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception publishEsxception)
                    {
                        logger.LogError(publishEsxception, "Can't publish message {MessageID} to the dead-letter queue",
                            eventArgs.BasicProperties.MessageId);

                        // Avoid Immediately trying the failed transfer again
                        await Task.Delay(settings.RetryDelayMilliseconds, stoppingToken);

                        await channel.BasicNackAsync(
                            deliveryTag: eventArgs.DeliveryTag,
                            multiple: false,
                            requeue: false,
                            cancellationToken: stoppingToken);

                        return;
                    }

                    await channel.BasicAckAsync(
                        deliveryTag: eventArgs.DeliveryTag,
                        multiple: false,
                        cancellationToken: stoppingToken);

                    logger.LogInformation("Worker sent ack for original Message {MessageId} after moving it to {DeadLetterQueue}",
                        eventArgs.BasicProperties.MessageId,
                        settings.DeadLetterQueue);
                }
                else
                {
                    logger.LogError(ex, "Failed to process message {MessageId}. Attempt number {AttemptNum}",
                 eventArgs.BasicProperties.MessageId, failedAttempts);

                    await channel.BasicNackAsync(
                        deliveryTag: eventArgs.DeliveryTag,
                        multiple: false,
                        requeue: false,
                        cancellationToken: stoppingToken);
                }
                return;
            }

            await channel.BasicAckAsync(
                deliveryTag: eventArgs.DeliveryTag,
                multiple: false,
                cancellationToken: stoppingToken);
        };



        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 10,
            global: false,
            cancellationToken: stoppingToken);

        await channel.BasicConsumeAsync(
            queue: settings.Queue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("Listening to queue {Queue}", settings.Queue);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private static long GetRejectedCount(IReadOnlyBasicProperties properties, string queueName)
    {
        if (properties.Headers is null || !properties.Headers.TryGetValue("x-death", out var deathHeader) || deathHeader is not IList<object?> deaths)
        {
            return 0;
        }

        foreach (var item in deaths)
        {
            if (item is not IDictionary<string, object?> death)
            {
                continue;
            }

            if (death.TryGetValue("queue", out var queueValue) &&
                ReadHeaderString(queueValue) == queueName &&
                death.TryGetValue("reason", out var reasonValue) &&
                ReadHeaderString(reasonValue) == "rejected" &&
                death.TryGetValue("count", out var countValue) &&
                countValue is long count)
            {
                return count;
            }
        }

        return 0;
    }

    private static string? ReadHeaderString(object? value) =>
        value switch
        {
            string text => text,
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            _ => null
        };


}