namespace Ledger.EventConsumer
{
    public class ProcessedTransactionEvent
    {
        public Guid MessageId { get; set; }
        public Guid TransactionId { get; set; }
        public Guid AccountId { get; set; }
        public decimal Amount { get; set; }
        public DateTime OccurredAt { get; set; }
        public string? Reason { get; set; }
        public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;

    }
}
