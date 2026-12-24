var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 64 * 1024; // 64 KB
});

builder.AddSerilog();
builder.AddOpenTelemetry();
builder.RegisterServices();

var app = builder.Build();

app.ConfigureApplication();

await app.RunAsync().ConfigureAwait(false);
