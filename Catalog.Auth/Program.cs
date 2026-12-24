var builder = WebApplication.CreateSlimBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 64 * 1024; // 64 KB
});

builder.WebHost.UseKestrelHttpsConfiguration();

builder.AddServiceDefaults();
builder.AddDefaultOpenApi();

builder.AddSerilog();

builder.RegisterServices();

var app = builder.Build();

app.ConfigureApplication();

await using (var scope = app.Services.CreateAsyncScope())
{
    var scopedProvider = scope.ServiceProvider;
    try
    {
        var authContext = scopedProvider.GetRequiredService<AuthDbContext>();
        var userManager = scopedProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scopedProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await AuthDbContextSeed.SeedAsync(authContext, userManager, roleManager).ConfigureAwait(false);
    }
#pragma warning disable CA1031
    catch (Exception e)
#pragma warning restore CA1031
    {
        Console.WriteLine(e);
    }
}

await app.RunAsync().ConfigureAwait(false);
