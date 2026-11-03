using Ledger.Domain;

namespace Ledger.Infrastructure.Messaging
{
    public interface IMessagePublisher
    {
        Task<bool> PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
    }
}
