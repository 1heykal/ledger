namespace Ledger.Domain
{
    public class Account
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string PasswordHash { get; set; }
        public DateOnly BirthDate { get; set; }
        public DateTime CreatedAt { get; set; }
        public decimal Balance { get; set; } = 0;
        public ICollection<AccountTransaction> Transactions { get; set; } = new HashSet<AccountTransaction>();

    }
}
