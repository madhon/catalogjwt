using Catalog.API.Application.Features.Products;

var builder = WebApplication.CreateSlimBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 64 * 1024; // 64 KB
});

builder.WebHost.UseKestrelHttpsConfiguration();

builder.AddServiceDefaults();
builder.AddDefaultOpenApi();

builder.AddMySerilogLogging();

builder.Services.Configure<AddProductChannelOptions>(
    builder.Configuration.GetSection(AddProductChannelOptions.SectionName));

builder.Services.AddMyApi()
    .AddMyInfrastructureDependencies()
    .AddApplicationServices();

var app = builder.Build();

app.UseForwardedHeaders();

app.UseDefaultOpenApi();

#pragma warning disable S125
//app.AddDefaultSecurityHeaders();
#pragma warning restore S125

app.UseMyRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseMyInfrastructure();
app.UseMyApi();

await app.RunAsync().ConfigureAwait(false);
