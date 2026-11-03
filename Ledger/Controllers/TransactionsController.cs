using Ledger.Features;
using Ledger.Features.Deposit;
using Ledger.Features.Withdraw;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TransactionsController : ControllerBase
    {

        [HttpPost("Deposit")]
        public async Task<ActionResult<DepositResult>> Deposit(IDepositService depositService, TransactionRequest request)
        {
            return await depositService.DepositAsync(request);
        }

        [HttpPost("Withdraw")]
        public async Task<ActionResult<WithdrawResult>> Withdraw(IWithdrawService withdrawService, TransactionRequest request)
        {
            return await withdrawService.WithdrawAsync(request);
        }
    }
}
