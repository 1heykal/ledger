using Ledger.Domain;

namespace Ledger.Features.Deposit
{
    public class DepositResult
    {
        public Guid IdempotencyKey { get; set; }
        public string Message { get; set; } = string.Empty;
        public Status Status { get; set; }
    }
}
