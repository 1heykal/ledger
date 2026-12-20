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
    [Collection(Options.PostgresCollection)]
    public class DepositAndWithdrawServiceTests : IDisposable
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITestOutputHelper _output;
        private readonly LedgerTestFactory _factory;
        private const int RequestsCount = 10;
        private const int DeductionAmount = 1;
        private const int DepositAmount = 10;

        public DepositAndWithdrawServiceTests(PostgresFixture fixture, ITestOutputHelper output)
        {
            _factory = new LedgerTestFactory(fixture.ApiConnectionString);
            _scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
            _output = output;
        }


        [Fact]
        public async Task DepositAndWithdraw_ManyConcurrentRequestsWithDiffIdempotencyKey_AddsAndDeductsSpecificAmountFromBalance()
        {
            var accountId = await TestAccountFactory.CreateAccountAsync(_scopeFactory);

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var oldBalance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            var depositTasks = Enumerable.Range(0, RequestsCount)
                .Select(_ => SendOneDepositAsync(accountId, Guid.NewGuid(), DepositAmount)).ToArray();

            var withDrawTasks = Enumerable.Range(0, RequestsCount)
                .Select(_ => SendOneWithdrawAsync(accountId, Guid.NewGuid(), DeductionAmount)).ToArray();

            var depositResults = await Task.WhenAll(depositTasks);
            var withdrawResults = await Task.WhenAll(withDrawTasks);

            var successCount = depositResults.Count(t => t.Status == Ledger.Domain.Status.Success) + withdrawResults.Count(t => t.Status == Ledger.Domain.Status.Success);
            var failedCount = depositResults.Count(t => t.Status == Ledger.Domain.Status.Failed) + withdrawResults.Count(t => t.Status == Ledger.Domain.Status.Failed);
            var insufficientFundsCount = depositResults.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "Insufficient funds") + withdrawResults.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "Insufficient funds");
            var errorCount = depositResults.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "An error has occurred.") + withdrawResults.Count(t => t.Status == Ledger.Domain.Status.Failed && t.Message == "An error has occurred.");

            var balance = await db.Accounts.Where(a => a.Id.Equals(accountId)).Select(a => a.Balance).FirstOrDefaultAsync();

            string details =
                    $"Success: {successCount}, Failed: {failedCount}, " +
                    $"Insufficient funds: {insufficientFundsCount}, Errors: {errorCount}, " +
                    $"Balance before: {oldBalance}, Balance after: {balance}";

            _output.WriteLine(details);

            _output.WriteLine(string.Join(Environment.NewLine, depositResults.Select((r, i) => $"Request {i}: {r.Status} — {r.Message}")));
            _output.WriteLine(string.Join(Environment.NewLine, withdrawResults.Select((r, i) => $"Request {i}: {r.Status} — {r.Message}")));


            HashSet<Guid> keys = [.. depositResults.Select(r => r.IdempotencyKey), .. withdrawResults.Select(r => r.IdempotencyKey)];

            var transactions = await db.AccountTransactions.CountAsync(t => keys.Contains(t.IdempotencyKey));
            var messgesCount = await db.OutboxMessages.CountAsync(t => keys.Contains(t.AccountTransaction.IdempotencyKey));


            Assert.True(
                transactions == RequestsCount * 2 &&
                messgesCount == RequestsCount * 2 &&
                successCount == RequestsCount * 2 &&
                failedCount == 0 &&
                insufficientFundsCount == 0 &&
                errorCount == 0 &&
                balance == oldBalance + (RequestsCount * DepositAmount) - (RequestsCount * DeductionAmount),
                details);

        }


        private async Task<DepositResult> SendOneDepositAsync(Guid accountId, Guid idempotencyKey, int amount)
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


        private async Task<WithdrawResult> SendOneWithdrawAsync(Guid accountId, Guid idempotencyKey, int amount)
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

        public void Dispose() => _factory.Dispose();
    }
}
