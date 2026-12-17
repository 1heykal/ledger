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
builder.Services.AddScoped<IDepositService, PessimisticDepositService>();
builder.Services.AddScoped<IWithdrawService, PessimisticWithdrawService>();


var app = builder.Build();
app.MapOpenApi();
app.MapScalarApiReference();

// Configure the HTTP request pipeline.



app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
