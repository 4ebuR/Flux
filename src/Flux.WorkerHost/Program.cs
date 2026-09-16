using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Infrastructure.Cadas;
using Flux.Infrastructure.Giis;
using Flux.Infrastructure.Persistence;
using Flux.WorkerHost;
using Microsoft.EntityFrameworkCore;

if (GiisProbe.IsRequested(args))
{
    Environment.ExitCode = await GiisProbe.RunAsync(args);
    return;
}

var builder = Host.CreateApplicationBuilder(args);

var fluxConnectionString = builder.Configuration.GetConnectionString("FluxDb")
    ?? throw new InvalidOperationException("ConnectionStrings:FluxDb не задан в конфигурации.");

builder.Services.Configure<WorkersOptions>(builder.Configuration.GetSection(WorkersOptions.SectionName));
builder.Services.AddFluxPersistence(fluxConnectionString);
builder.Services.AddFluxGiis(builder.Configuration);
builder.Services.AddFluxCadas(builder.Configuration);
builder.Services.AddScoped<LotLoadInbound>();
builder.Services.AddScoped<LotLoadOutbound>();
builder.Services.AddScoped<LotLoadParentWatch>();
builder.Services.AddSingleton<INotificationSink, LoggingNotificationSink>();
builder.Services.AddHostedService<HealthWorker>();
builder.Services.AddHostedService<SenderWorker>();
builder.Services.AddHostedService<CheckWorker>();
builder.Services.AddHostedService<ArchiveWorker>();
builder.Services.AddHostedService<InboundWorker>();
builder.Services.AddHostedService<OutboundWorker>();
builder.Services.AddHostedService<ParentWatchWorker>();

var host = builder.Build();

if (builder.Environment.IsDevelopment())
{
    using var scope = host.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FluxDbContext>();
    await db.Database.MigrateAsync();
}

await host.RunAsync();
