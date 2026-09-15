using Flux.Infrastructure.Giis;
using Flux.Infrastructure.Persistence;
using Flux.WorkerHost;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

var fluxConnectionString = builder.Configuration.GetConnectionString("FluxDb")
    ?? throw new InvalidOperationException("ConnectionStrings:FluxDb не задан в конфигурации.");

builder.Services.Configure<WorkersOptions>(builder.Configuration.GetSection(WorkersOptions.SectionName));
builder.Services.AddFluxPersistence(fluxConnectionString);
builder.Services.AddFluxGiis(builder.Configuration);
builder.Services.AddHostedService<HealthWorker>();
builder.Services.AddHostedService<SenderWorker>();
builder.Services.AddHostedService<CheckWorker>();
builder.Services.AddHostedService<ArchiveWorker>();

var host = builder.Build();

if (builder.Environment.IsDevelopment())
{
    using var scope = host.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FluxDbContext>();
    await db.Database.MigrateAsync();
}

await host.RunAsync();
