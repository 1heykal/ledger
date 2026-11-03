using Ledger.Domain;

namespace Ledger.Infrastructure.Messaging
{
    public class FakeMessagePublisher : IMessagePublisher
    {
        public async Task<bool> PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            await Task.Delay(1000, cancellationToken);
            // return false;

            // throw new Exception();
            return true;
        }
    }
}
