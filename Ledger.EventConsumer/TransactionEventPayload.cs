namespace Ledger.EventConsumer
{
    public class TransactionEventPayload
    {
        public Guid TransactionId { get; set; }
        public Guid AccountId { get; set; }
        public decimal Amount { get; set; }
        public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
        public string? Reason { get; set; }
    }
}
