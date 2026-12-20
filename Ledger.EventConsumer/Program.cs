using Ledger.EventConsumer;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContext<LedgerEventConsumingDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("ConsumerDatabase"));
});

builder.Services.AddScoped<TransactionEventProcessor>();

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));

builder.Services.AddHostedService<Worker>();


var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<LedgerEventConsumingDbContext>();
    await dbContext.Database.MigrateAsync();
}

host.Run();
