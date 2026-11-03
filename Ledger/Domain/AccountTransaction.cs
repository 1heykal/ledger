using System.ComponentModel.DataAnnotations.Schema;

namespace Ledger.Domain
{
    public class AccountTransaction
    {
        public Guid Id { get; set; }
        public decimal Amount { get; set; }

        [ForeignKey(nameof(Account))]
        public Guid AccountId { get; set; }

        public Account Account { get; set; }

        public Guid IdempotencyKey { get; set; }

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        public Status Status { get; set; } = Status.InProgress;

        public Type Type { get; set; }
    }
}
