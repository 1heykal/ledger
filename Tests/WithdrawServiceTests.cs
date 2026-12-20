using Ledger.Data;
using Ledger.Features.Withdraw;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Tests
{
    [Collection(Options.PostgresCollection)]
    public class WithdrawServiceTests : IDisposable
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITestOutputHelper _output;
        private readonly LedgerTestFactory _factory;

        private const int RequestsCount = 10;
        private const int DeductionAmount = 1;

        public WithdrawServiceTests(PostgresFixture fixture, ITestOutputHelper output)
        {
            _factory = new LedgerTestFactory(fixture.ApiConnectionString);
            _scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
            _output = output;
        }

        [Fact]
        public async Task Withdraw_ManyConcurrentRequestsWithSameIdempotencyKey_PresistOnlyOne()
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
            var outboxMessageCount = await db.OutboxMessages.CountAsync(t => t.AccountTransaction.IdempotencyKey.Equals(idempotencyKey));

            var balance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();



            Assert.True(transactionsCount == 1 &&
                outboxMessageCount == 1 &&
                balance == (oldBalance - 100));
        }

        [Fact]
        public async Task Withdraw_ManyConcurrentRequestsWithDiffIdempotencyKey_Deducts50FromBalance()
        {
            var accountId = await TestAccountFactory.CreateAccountAsync(_scopeFactory);


            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();


            var tasks = Enumerable.Range(0, RequestsCount)
                .Select(_ => SendOneAsync(accountId, Guid.NewGuid(), 1));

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
                balance == oldBalance - RequestsCount * DeductionAmount,
                details);

        }


        private async Task<WithdrawResult> SendOneAsync(Guid accountId, Guid idempotencyKey, int amount)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var logger = scope.ServiceProvider.GetRequiredService<ILogger<PessimisticWithdrawService>>();


            var service = new PessimisticWithdrawService(db, logger);

            return await service.WithdrawAsync(new Ledger.Features.TransactionRequest
            {
                AccountId = accountId,
                Amount = amount,
                IdempotencyKey = idempotencyKey,

            });
        }

        public void Dispose()
        {
            _factory.Dispose();
        }
    }
}
