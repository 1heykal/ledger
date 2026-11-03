namespace Ledger.Features.Deposit
{
    public interface IDepositService
    {
        Task<DepositResult> DepositAsync(TransactionRequest request);
    }
}
