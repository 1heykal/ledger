using System;
using System.Collections.Generic;
using System.Text;
using Testcontainers.RabbitMq;

namespace Tests
{
    public sealed class RabbitMqFixture : IAsyncLifetime
    {
        private readonly RabbitMqContainer _container =
            new RabbitMqBuilder("rabbitmq:4-management")
            .WithUsername("ledger-test")
            .WithPassword("ledger-test-password")
            .Build();

        public string ConnectionString => _container.GetConnectionString();
        public Task DisposeAsync() => _container.DisposeAsync().AsTask();
        public async Task InitializeAsync()
        {
            await _container.StartAsync();

            var result = await _container.ExecAsync(new[]
            {
                "rabbitmqctl",
                "set_policy",
                "--priority", "10",
                "--apply-to", "queues",
                "ledger-events-retry",
                @"^ledger\.events$",
                """{"dead-letter-exchange":"","dead-letter-routing-key":"ledger.events.retry"}"""
            });

            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"Failed to configure RabbitMQ retry policy: {result.Stderr}");
            }
        }

    }
}
