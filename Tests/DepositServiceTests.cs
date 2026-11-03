using Ledger.Data;
using Ledger.Features.Deposit;
using Ledger.Features.Withdraw;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Tests
{
    public class DepositServiceTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITestOutputHelper _output;

        private const int RequestsCount = 10;
        private const int DeductionAmount = 1;

        public DepositServiceTests(WebApplicationFactory<Program> factory, ITestOutputHelper output)
        {
            _scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
            _output = output;
        }

        [Fact]
        public async Task Deposit_ManyConcurrentRequestsWithSameIdempotencyKey_PresistOnlyOne()
        {
            var idempotencyKey = Guid.NewGuid();
            var accountId = new Guid("7274de53-76b4-41e7-9c1b-e57a67a7590c");

            await using var scope = _scopeFactory.CreateAsyncScope();


            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();


            var tasks = Enumerable.Range(0, RequestsCount)
             .Select(_ => SendOneAsync(accountId, idempotencyKey, 100));

            await Task.WhenAll(tasks);

            var transactionsCount = await db.AccountTransactions.CountAsync(t => t.IdempotencyKey.Equals(idempotencyKey));
            var outboxMessageCount = await db.OutboxMessages.CountAsync(t => t.AccountTransaction.IdempotencyKey.Equals(idempotencyKey));

            var balance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();



            Assert.True(transactionsCount == 1 &&
                outboxMessageCount == 1 &&
                balance == (oldBalance + 100));
        }

        [Fact]
        public async Task Deposit_ManyConcurrentRequestsWithDiffIdempotencyKey_AddsSpecificAmountToBalance()
        {
            var accountId = new Guid("7274de53-76b4-41e7-9c1b-e57a67a7590c");

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            var tasks = Enumerable.Range(0, RequestsCount)
                .Select(_ => SendOneAsync(accountId, Guid.NewGuid(), 1));

            var results = await Task.WhenAll(tasks);

            var successCount = results.Count(t => t.Status == Ledger.Domain.Status.Success);
            var failedCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed);
            var insufficientFundsCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "Insufficient funds");
            var errorCount = results.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "Error has occured");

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
                balance == oldBalance + RequestsCount * DeductionAmount,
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
    }
}
