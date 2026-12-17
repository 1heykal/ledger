using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.Text;
using Tests;
using RabbitMQ.Client;

namespace Ledger.EventConsumer
{
    public class WorkerRetryTests : IClassFixture<RabbitMqFixture>
    {
        private readonly RabbitMqFixture _rabbitMq;

        public WorkerRetryTests(RabbitMqFixture rabbitMq)
        {
            _rabbitMq = rabbitMq;
        }

        private IHost CreateWorkerHost()
        {
            var uri = new Uri(_rabbitMq.ConnectionString);
            var crednetials = uri.UserInfo.Split(':', 2);

            var builder = Host.CreateApplicationBuilder();

            builder.Services.Configure<RabbitMqOptions>(options =>
            {
                options.Host = uri.Host;
                options.Port = uri.Port;
                options.Username = Uri.UnescapeDataString(crednetials[0]);
                options.Password = Uri.UnescapeDataString(crednetials[1]);
                options.Queue = "ledger.events";
                options.RetryQueue = "ledger.events.retry";
                options.DeadLetterQueue = "ledger.events.dead";
                options.RetryDelayMilliseconds = 100;
                options.MaxRetryAttempts = 3;
            });

            builder.Services.AddHostedService<Worker>();

            return builder.Build();
        }

        [Fact]
        public async Task MalfomredMessage_IsRetried_ThenSentToDeadLetterQueue()
        {
            using var host = CreateWorkerHost();

            var factory = new ConnectionFactory
            {
                Uri = new Uri(_rabbitMq.ConnectionString),
            };

            await using var connection = await factory.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync();

            await channel.QueueDeclareAsync(
                queue: "ledger.events",
                durable: true,
                exclusive: false,
                autoDelete: false
                    );

            await channel.QueueDeclareAsync(
                queue: "ledger.events.dead",
                durable: true,
                exclusive: false,
                autoDelete: false
                );


            await host.StartAsync();

            var messageId = Guid.NewGuid().ToString();
            var properities = new BasicProperties { MessageId = messageId };
            var body = Encoding.UTF8.GetBytes("{ Invalid json");

            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: "ledger.events",
                mandatory: true,
                basicProperties: properities,
                body: body
                );

            BasicGetResult? deadLetter = null;

            var deadline = DateTime.UtcNow.AddSeconds(10);

            while (deadLetter is null && DateTime.UtcNow < deadline)
            {
                deadLetter = await channel.BasicGetAsync(
                    queue: "ledger.events.dead",
                    autoAck: true
                    );

                if (deadLetter is null)
                {
                    await Task.Delay(50);
                }
            }

            Assert.NotNull(deadLetter);
            Assert.Equal(messageId, deadLetter.BasicProperties.MessageId);
        }
    }
}
