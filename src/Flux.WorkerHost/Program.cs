using Flux.Application.Giis;
using Flux.Application.LotLoad;
using Microsoft.Extensions.Configuration;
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
builder.Configuration
    .AddJsonFile("appsettings.Development.local.json", optional: true, reloadOnChange: true)
    .AddJsonFile("appsettings.Production.local.json", optional: true, reloadOnChange: true);

var fluxConnectionString = builder.Configuration.GetConnectionString("FluxDb")
    ?? throw new InvalidOperationException("ConnectionStrings:FluxDb не задан в конфигурации.");

builder.Services.Configure<LotLoadOptions>(builder.Configuration.GetSection(LotLoadOptions.SectionName));
builder.Services.AddScoped(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LotLoadOptions>>().Value);
builder.Services.Configure<WorkersOptions>(builder.Configuration.GetSection(WorkersOptions.SectionName));
builder.Services.AddFluxPersistence(fluxConnectionString);
builder.Services.AddFluxGiis(builder.Configuration);
builder.Services.AddFluxCadas(builder.Configuration);
builder.Services.AddScoped<LotLoadInbound>();
builder.Services.AddScoped<LotLoadOutbound>();
builder.Services.AddScoped<LotLoadParentWatch>();
builder.Services.AddScoped<IGoalPlanner, LotLoadPlanner>();
builder.Services.AddScoped<DuplicateSearchPlanner>();
builder.Services.AddScoped<DuplicateSearchProgress>();
builder.Services.AddScoped<GoalProgress>();
builder.Services.AddScoped<GiisQueryCloser>();
builder.Services.AddSingleton<INotificationSink, LoggingNotificationSink>();
builder.Services.AddHostedService<HealthWorker>();
builder.Services.AddHostedService<SenderWorker>();
builder.Services.AddHostedService<CheckWorker>();
builder.Services.AddHostedService<ArchiveWorker>();
builder.Services.AddHostedService<DuplicateSearchWorker>();
if (builder.Configuration.GetValue("Workers:EnableCadasWorkers", false))
{
    builder.Services.AddHostedService<InboundWorker>();
    builder.Services.AddHostedService<ParentWatchWorker>();
    builder.Services.AddHostedService<GoalProgressWorker>();
    builder.Services.AddHostedService<OutboundWorker>();
}

var host = builder.Build();

if (builder.Environment.IsDevelopment())
{
    using var scope = host.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FluxDbContext>();
    await db.Database.MigrateAsync();
}

await host.RunAsync();
