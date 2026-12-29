using Azure.Messaging.ServiceBus;
using QuotesApi.Extensions;
using QuotesWorker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("ServiceBus");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Connection string 'ServiceBus' is missing. Set it in user-secrets.");

// Hide the SQL text, so the worker's own log lines are easy to read.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);

// The same database setup as the API.
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton(_ => new ServiceBusClient(connectionString));
builder.Services.AddHostedService<NotificationWorker>();
builder.Services.AddHostedService<AuditWorker>();

await builder.Build().RunAsync();
