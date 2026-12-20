using Ledger.Data;
using Ledger.Domain;
using Ledger.Features.Deposit;
using Ledger.Features.Withdraw;
using Ledger.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHostedService<OutboxDispatcher>();
// Add services to the container.

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOpenApi();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));


builder.Services.AddSingleton<IMessagePublisher, RabbitMqMessagePublisher>();

var concurrencyStrategy = builder.Configuration["Concurrency:Strategy"] ?? "Pessimistic";

if (string.Equals(concurrencyStrategy, "Optimistic", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IDepositService, OptimisticDepositService>();
    builder.Services.AddScoped<IWithdrawService, OptimisticWithdrawService>();
}
else if (string.Equals(concurrencyStrategy, "Pessimistic", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IDepositService, PessimisticDepositService>();
    builder.Services.AddScoped<IWithdrawService, PessimisticWithdrawService>();
}
else
{
    throw new InvalidOperationException(
        $"Unknown concurrency strategy '{concurrencyStrategy}'. Use 'Optimistic' or 'Pessimistic'.");
}

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.MapOpenApi();
app.MapScalarApiReference();

// Configure the HTTP request pipeline.



app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
