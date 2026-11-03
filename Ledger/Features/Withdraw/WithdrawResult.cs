using Ledger.Domain;

namespace Ledger.Features.Withdraw
{
    public class WithdrawResult
    {
        public Guid IdempotencyKey { get; set; }
        public string Message { get; set; } = string.Empty;
        public Status Status { get; set; }
    }
}
