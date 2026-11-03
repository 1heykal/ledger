using Ledger.Data;
using Ledger.Domain;
using Ledger.Features.Withdraw;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Text.Json;

namespace Ledger.Features.Deposit
{
    public class PessimisticDepositService : IDepositService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly ILogger<PessimisticDepositService> _logger;

        private const int MaxAttempts = 10;
        private const int BaseDelay = 50;
        private const int DelayCap = 500;


        public PessimisticDepositService(ApplicationDbContext dbContext, ILogger<PessimisticDepositService> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        public async Task<DepositResult> DepositAsync(TransactionRequest request)
        {

            if (request.Amount <= 0)
            {
                throw new BadHttpRequestException("Deposit amount must be greater than zero.", 400);
            }

            int retryCount = 0;
            do
            {
                using var dbTransaction = await _dbContext.Database.BeginTransactionAsync();

                var outboxMessage = new OutboxMessage();

                var account = await _dbContext.Accounts
                    .FromSqlInterpolated($"select *, xmin from \"Accounts\" where \"Id\" = {request.AccountId} for update")
                    .SingleOrDefaultAsync();

                if (account is null)
                {
                    // will add a global exception handler later, with error response rather than exception.
                    throw new BadHttpRequestException("Account not Found.", 404);
                }

                var transaction = await _dbContext.AccountTransactions
                    .FirstOrDefaultAsync(t => t.IdempotencyKey.Equals(request.IdempotencyKey));

                var result = new DepositResult
                {
                    IdempotencyKey = request.IdempotencyKey,
                };

                if (transaction is not null)
                {
                    result.Status = transaction.Status;
                    return result;
                }

                transaction = new AccountTransaction
                {
                    AccountId = request.AccountId,
                    Amount = request.Amount,
                    Type = Domain.Type.Deposit,
                    IdempotencyKey = request.IdempotencyKey
                };

                await _dbContext.AccountTransactions.AddAsync(transaction);

                TransactionEventPayload payload = new TransactionEventPayload
                {
                    AccountId = account.Id,
                    Amount = transaction.Amount,
                    TransactionId = transaction.Id

                };


                outboxMessage.EventType = EventType.DepositSucceeded;
                outboxMessage.AccountTransactionId = transaction.Id;
                outboxMessage.Payload = JsonSerializer.Serialize(payload);
                await _dbContext.OutboxMessages.AddAsync(outboxMessage);

                account.Balance += request.Amount;
                transaction.Status = Status.Success;

                try
                {
                    await _dbContext.SaveChangesAsync();
                    await dbTransaction.CommitAsync();
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    int attempt = retryCount + 1;

                    if (attempt == MaxAttempts)
                    {
                        _logger.LogError("Deposit concurrency retries exhausted after {AttemptCount} attempts.", attempt);

                        //_logger.LogError(ex, "Deposit concurrency retries exhausted after {AttemptCount} attempts.", attempt);
                    }
                    else
                    {

                        //                        _logger.LogWarning(ex, "Deposit concurrency conflict on attempt {Attempt}/{MaxAttempts}; retrying.",
                        //attempt,
                        //MaxAttempts);

                        _logger.LogWarning("Deposit concurrency conflict on attempt {Attempt}/{MaxAttempts}; retrying.",
            attempt,
            MaxAttempts);
                    }

                    _dbContext.ChangeTracker.Clear();

                    int maxDelay = Math.Min(DelayCap, BaseDelay * (int)Math.Pow(2, attempt - 1));
                    int delay = Random.Shared.Next(0, 50);

                    await Task.Delay(delay);
                    continue;
                }
                catch (DbUpdateException ex)
                {

                    if (ex.InnerException is PostgresException pex && pex.SqlState == "23505" && pex.ConstraintName == "IX_AccountTransactions_IdempotencyKey")
                    {
                        transaction = await _dbContext.AccountTransactions.FirstOrDefaultAsync(t => t.IdempotencyKey.Equals(request.IdempotencyKey));
                        if (transaction != null)
                        {
                            result.Status = transaction.Status;
                            return result;
                        }

                    }
                    _logger.LogError(ex, "Database update failed while processing a Deposit.");


                    result.Status = Domain.Status.Failed;
                    result.Message = "Error has occured";
                    return result;
                }

                if (transaction.Status is Domain.Status.Success)
                {
                    result.Message = $"An ammount of {request.Amount} have been deposited in your account, balance is {account.Balance} now.";
                }

                result.Status = transaction.Status;
                return result;

            } while (++retryCount < 3);

            return new DepositResult
            {
                IdempotencyKey = request.IdempotencyKey,
                Status = Domain.Status.Failed,
                Message = "Error has occured"
            };


        }

    }
}
