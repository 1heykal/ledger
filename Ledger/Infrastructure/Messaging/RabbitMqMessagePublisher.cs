using Ledger.Domain;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using System.Text;
using System.Text.Json.Serialization;

namespace Ledger.Infrastructure.Messaging
{
    public class RabbitMqMessagePublisher : IMessagePublisher, IAsyncDisposable
    {
        private readonly ConnectionFactory _connectionFactory;
        private IConnection? _connection;

        private IChannel? _channel;

        private string _queueName = string.Empty;
        public RabbitMqMessagePublisher(IOptions<RabbitMqOptions> options)
        {
            _connectionFactory = new ConnectionFactory
            {
                HostName = options.Value.Host,
                Port = options.Value.Port,

                UserName = options.Value.Username,
                Password = options.Value.Password,
            };

            _queueName = options.Value.Queue;
        }

        public async Task<bool> PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            _connection ??= await _connectionFactory.CreateConnectionAsync(cancellationToken);

            var channelOptions = new CreateChannelOptions(publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true);

            if (_channel is null)
            {
                _channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);
                await _channel.QueueDeclareAsync(queue: _queueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            }

            var body = Encoding.UTF8.GetBytes(message.Payload);
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = message.Id.ToString(),
                Type = message.EventType.ToString(),
            };

            await _channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: _queueName,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);

            return true;

        }

        public async ValueTask DisposeAsync()
        {

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
            }
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
            }

        }
    }
}
