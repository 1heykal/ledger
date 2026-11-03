namespace Ledger.Features.Withdraw
{
    public interface IWithdrawService
    {
        Task<WithdrawResult> WithdrawAsync(TransactionRequest request);
    }
}
