using ConsentCameraOps.Client;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);

// Run as a normal console app while debugging, and as a Windows Service after
// installation. The service name is intentionally explicit for auditability.
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "Consent Camera Ops Client";
});

builder.Services.Configure<ClientOptions>(
    builder.Configuration.GetSection("Client"));
builder.Services.AddSingleton<ConsentPrompt>();
builder.Services.AddSingleton<CameraStreamer>();
builder.Services.AddHostedService<Worker>();

var app = builder.Build();

var options = app.Services.GetRequiredService<IOptions<ClientOptions>>().Value;
options.Validate();

app.Run();
