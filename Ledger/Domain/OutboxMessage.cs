using System.ComponentModel.DataAnnotations.Schema;

namespace Ledger.Domain
{
    public class OutboxMessage
    {
        public Guid Id { get; set; }


        [ForeignKey(nameof(AccountTransaction))]
        public Guid AccountTransactionId { get; set; }
        public AccountTransaction AccountTransaction { get; set; }
        public string Payload { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? PublishedAt { get; set; }
        public EventType EventType { get; set; }
        public int RetryCount { get; set; }
        public DateTime? NextAttemptAt { get; set; }

    }
}
