using Flux.Application.Giis;
using Flux.Infrastructure.Persistence;
using Flux.Web.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration
    .AddJsonFile("appsettings.Development.local.json", optional: true, reloadOnChange: false)
    .AddJsonFile("appsettings.Production.local.json", optional: true, reloadOnChange: false);

var fluxConnectionString = builder.Configuration.GetConnectionString("FluxDb")
    ?? throw new InvalidOperationException("ConnectionStrings:FluxDb не задан.");

builder.Services.AddFluxPersistence(fluxConnectionString);
builder.Services.AddScoped<GiisReadInquiry>();
builder.Services.AddScoped<TaskScreenInquiry>();
builder.Services.AddScoped<ScreenGate>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();
app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
app.Run();
