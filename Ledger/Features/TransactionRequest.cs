namespace Ledger.Features
{
    public class TransactionRequest
    {
        public Guid IdempotencyKey { get; set; }
        public decimal Amount { get; set; }
        public Guid AccountId { get; set; }

    }
}
