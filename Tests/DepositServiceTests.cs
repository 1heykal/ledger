using Ledger.Data;
using Ledger.Domain;
using Ledger.Features.Deposit;
using Ledger.Features.Withdraw;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Transactions;
using Xunit.Abstractions;

namespace Tests
{
    [Collection(Options.PostgresCollection)]
    public class DepositServiceTests : IDisposable
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITestOutputHelper _output;

        private const int RequestsCount = 10;
        private const int DepositAmount = 10;

        private readonly LedgerTestFactory _factory;
        public DepositServiceTests(PostgresFixture fixture, ITestOutputHelper output)
        {
            _factory = new LedgerTestFactory(fixture.ApiConnectionString);
            _scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
            _output = output;
        }

        [Fact]
        public async Task Deposit_ManyConcurrentRequestsWithSameIdempotencyKey_PresistOnlyOne()
        {
            var idempotencyKey = Guid.NewGuid();
            var accountId = await TestAccountFactory.CreateAccountAsync(_scopeFactory);

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();


            var tasks = Enumerable.Range(0, RequestsCount)
             .Select(_ => SendOneAsync(accountId, idempotencyKey, 100));

            await Task.WhenAll(tasks);

            var transactionsCount = await db.AccountTransactions.CountAsync(t => t.IdempotencyKey.Equals(idempotencyKey));
            var outboxMessageCount = await db.OutboxMessages.CountAsync(m => m.AccountTransaction.IdempotencyKey.Equals(idempotencyKey));

            var balance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();



            Assert.True(transactionsCount == 1 &&
                outboxMessageCount == 1 &&
                balance == (oldBalance + 100));
        }

        [Fact]
        public async Task Deposit_ManyConcurrentRequestsWithDiffIdempotencyKey_AddsSpecificAmountToBalance()
        {
            var accountId = await TestAccountFactory.CreateAccountAsync(_scopeFactory);

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            var tasks = Enumerable.Range(0, RequestsCount)
                .Select(_ => SendOneAsync(accountId, Guid.NewGuid(), DepositAmount));

            var results = await Task.WhenAll(tasks);

            var successCount = results.Count(t => t.Status == Ledger.Domain.Status.Success);
            var failedCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed);
            var insufficientFundsCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "Insufficient funds");
            var errorCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "An error has occurred.");

            var balance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            string details =
                    $"Success: {successCount}, Failed: {failedCount}, " +
                    $"Insufficient funds: {insufficientFundsCount}, Errors: {errorCount}, " +
                    $"Balance before: {oldBalance}, Balance after: {balance}";

            _output.WriteLine(details);

            _output.WriteLine(string.Join(Environment.NewLine, results.Select((r, i) => $"Request {i}: {r.Status} — {r.Message}")));


            Assert.True(
                successCount == RequestsCount &&
                failedCount == 0 &&
                insufficientFundsCount == 0 &&
                errorCount == 0 &&
                balance == oldBalance + RequestsCount * DepositAmount,
                details);

        }


        private async Task<DepositResult> SendOneAsync(Guid accountId, Guid idempotencyKey, int amount)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var logger = scope.ServiceProvider.GetRequiredService<ILogger<PessimisticDepositService>>();


            var service = new PessimisticDepositService(db, logger);

            return await service.DepositAsync(new Ledger.Features.TransactionRequest
            {
                AccountId = accountId,
                Amount = amount,
                IdempotencyKey = idempotencyKey,

            });
        }

        [Fact]
        public async Task Deposit_PostgresSqlExceptionWhenSavingOutboxMessage_RollsBackTransaction()
        {
            var idemptencyKey = Guid.NewGuid();
            var accountId = await TestAccountFactory.CreateAccountAsync(_scopeFactory);

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            DepositResult result;

            try
            {
                await db.Database.ExecuteSqlRawAsync("""
                create or replace function test_reject_outbox_insert()
                returns trigger
                language plpgsql
                as $$
                begin
                    raise exception 'Forced outbox insert failure for integration test';
                end;
                $$;
                """);

                await db.Database.ExecuteSqlRawAsync("""
                create trigger test_reject_outbox_insert
                before insert on "OutboxMessages"
                for each row
                execute function test_reject_outbox_insert();
                """);


                result = await SendOneAsync(accountId, idemptencyKey, 100);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync(""""
                    drop trigger if exists test_reject_outbox_insert
                    on "OutboxMessages";
                    """");

                await db.Database.ExecuteSqlRawAsync("""
                    drop function if exists test_reject_outbox_insert();
                    """);
            }

            await using var newScope = _scopeFactory.CreateAsyncScope();
            var newDb = newScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var newBalnace = await newDb.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();
            var transactionsCount = await newDb.AccountTransactions.CountAsync(t => t.IdempotencyKey.Equals(idemptencyKey));
            var outboxMessgesCount = await newDb.OutboxMessages.CountAsync(m => m.AccountTransaction.IdempotencyKey.Equals(idemptencyKey));


            Assert.True(0 == outboxMessgesCount && 0 == transactionsCount && oldBalance == newBalnace && result.Status == Status.Failed);
        }


        public void Dispose()
        {
            _factory.Dispose();
        }
    }
}