using Ledger.Data;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Text;
using Testcontainers.PostgreSql;
using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Ledger.EventConsumer;

namespace Tests
{
    public sealed class PostgresFixture : IAsyncLifetime
    {

        private readonly PostgreSqlContainer _container =
            new PostgreSqlBuilder("postgres:16.15-trixie")
            .WithDatabase("ledger_testdb")
            .WithUsername("postgres")
            .WithPassword("test-only-password")
            .Build();

        private const string ConsumerDatabaseName = "ledger_consumer_testdb";

        public string ApiConnectionString => _container.GetConnectionString();

        public string ConsumerConnectionString
        {
            get
            {
                var builder = new NpgsqlConnectionStringBuilder(ApiConnectionString)
                {
                    Database = ConsumerDatabaseName
                };

                return builder.ConnectionString;
            }
        }



        public async Task InitializeAsync()
        {
            await _container.StartAsync();

            await using var connection = new NpgsqlConnection(ApiConnectionString);
            await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = $"""CREATE DATABASE "{ConsumerDatabaseName}";""";
            await command.ExecuteNonQueryAsync();

            // Apply the API Project's Migrations.
            var apiOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(ApiConnectionString)
                .Options;

            await using (var dbContext = new ApplicationDbContext(apiOptions))
            {
                await dbContext.Database.MigrateAsync();
            }

            // Apply the consumer project's migrations
            var consumerOptions = new DbContextOptionsBuilder<LedgerEventConsumingDbContext>()
                .UseNpgsql(ConsumerConnectionString)
                .Options;

            await using (var dbContext = new LedgerEventConsumingDbContext(consumerOptions))
            {
                await dbContext.Database.MigrateAsync();
            }
        }

        public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    }
}
