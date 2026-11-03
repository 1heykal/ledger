using Ledger.Data;
using Ledger.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Data.Common;
using System.Security.Principal;
using System.Text.Json;

namespace Ledger.Features.Withdraw
{
    public class PessimisticWithdrawService : IWithdrawService
    {
        private const int MaxAttempts = 10;
        private readonly ApplicationDbContext _dbContext;
        private readonly ILogger<PessimisticWithdrawService> _logger;

        private const int BaseDelay = 50;

        private const int DelayCap = 500;

        public PessimisticWithdrawService(ApplicationDbContext dbContext, ILogger<PessimisticWithdrawService> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }


        public async Task<WithdrawResult> WithdrawAsync(TransactionRequest request)
        {
            if (request.Amount <= 0)
            {
                throw new BadHttpRequestException("Withdrawal amount must be greater than zero.", 400);
            }

            int retryCount = 0;
            do
            {
                using var dbTransaction = await _dbContext.Database.BeginTransactionAsync();

                var outboxMessage = new OutboxMessage();

                // 1. check if account exists, exists proceed, not throw.
                var account = await _dbContext.Accounts
                    .FromSqlInterpolated($"SELECT *, xmin FROM \"Accounts\" WHERE \"Id\" = {request.AccountId} FOR UPDATE")
                    .SingleOrDefaultAsync();

                if (account is null)
                {
                    throw new BadHttpRequestException("Account not found.", 404);
                }

                // 2. check if transaction exists, exist return its result, otherwise proceed.
                var transaction = await _dbContext.AccountTransactions
                    .FirstOrDefaultAsync(t => t.IdempotencyKey.Equals(request.IdempotencyKey));

                var result = new WithdrawResult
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
                    IdempotencyKey = request.IdempotencyKey,
                    AccountId = request.AccountId,
                    Amount = request.Amount,
                    Type = Domain.Type.Withdraw,
                };

                // message

                TransactionEventPayload payload = new TransactionEventPayload
                {
                    AccountId = account.Id,
                    Amount = transaction.Amount
                };

                if (transaction.Amount <= account.Balance)
                {
                    account.Balance -= request.Amount;
                    transaction.Status = Domain.Status.Success;
                    outboxMessage.EventType = EventType.WithdrawalSucceeded;
                }
                else
                {
                    transaction.Status = Domain.Status.Failed;
                    result.Message = "InSufficient Funds";
                    outboxMessage.EventType = EventType.WithdrawalRejected;
                    payload.Reason = "InSufficient Funds";
                }

                result.Status = transaction.Status;

                await _dbContext.AccountTransactions.AddAsync(transaction);

                payload.TransactionId = transaction.Id;
                outboxMessage.AccountTransactionId = transaction.Id;
                outboxMessage.Payload = JsonSerializer.Serialize(payload);

                await _dbContext.OutboxMessages.AddAsync(outboxMessage);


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
                        _logger.LogError("Withdrawal concurrency retries exhausted after {AttemptCount} attempts.", attempt);

                        //_logger.LogError(ex, "Withdrawal concurrency retries exhausted after {AttemptCount} attempts.", attempt);
                    }
                    else
                    {

                        //                        _logger.LogWarning(ex, "Withdrawal concurrency conflict on attempt {Attempt}/{MaxAttempts}; retrying.",
                        //attempt,
                        //MaxAttempts);

                        _logger.LogWarning("Withdrawal concurrency conflict on attempt {Attempt}/{MaxAttempts}; retrying.",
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
                    _logger.LogError(ex, "Database update failed while processing a withdrawal.");

                    result.Status = Domain.Status.Failed;
                    result.Message = "Error has occured";
                    return result;
                }

                if (transaction.Status is Domain.Status.Success)
                {
                    result.Message = $"An ammount of {request.Amount} have been withdrawn from your account, balance is {account.Balance} now.";
                }

                return result;

            } while (++retryCount < MaxAttempts);


            return new WithdrawResult
            {
                IdempotencyKey = request.IdempotencyKey,
                Status = Domain.Status.Failed,
                Message = "Error has occured"
            };

        }


    }
}
