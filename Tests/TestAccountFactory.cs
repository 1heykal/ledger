using Ledger.Data;
using Ledger.Domain;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace Tests
{
    internal static class TestAccountFactory
    {
        public static async Task<Guid> CreateAccountAsync(IServiceScopeFactory scopeFactory, decimal startingBalance = 10_000m)
        {
            var accountId = Guid.NewGuid();

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var account = new Account
            {
                Id = accountId,
                Name = "Test account",
                Email = $"test-{accountId}@example.invalid",
                PasswordHash = "not-a-real-hash",
                BirthDate = new DateOnly(2000, 1, 1),
                CreatedAt = DateTime.UtcNow,
                Balance = startingBalance
            };

            db.Accounts.Add(account);
            await db.SaveChangesAsync();
            return accountId;
        }
    }
}
