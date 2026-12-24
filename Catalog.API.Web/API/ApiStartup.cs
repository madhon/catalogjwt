namespace Catalog.API.Web.API;

using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Catalog.API.Web.Extensions;
using ZiggyCreatures.Caching.Fusion;

internal static class ApiStartup
{
    private const string CatalogRateLimitPolicy = "catalog-user-or-ip";

#pragma warning disable MA0051
    public static IServiceCollection AddMyApi(this IServiceCollection services)
#pragma warning restore MA0051
    {
		ArgumentNullException.ThrowIfNull(services);

		services.Configure<ForwardedHeadersOptions>(opts =>
		{
			opts.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
			opts.KnownIPNetworks.Clear();
			opts.KnownProxies.Clear();
		});

		services.ConfigureHttpJsonOptions(options =>
		{
			options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
			options.SerializerOptions.Converters.Add(new BrandId.BrandIdSystemTextJsonConverter());
			options.SerializerOptions.Converters.Add(new ProductId.ProductIdSystemTextJsonConverter());
		});

        services.AddRateLimiter(rlo =>
        {
            rlo.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            rlo.AddPolicy(CatalogRateLimitPolicy, context =>
            {
                // Partition by authenticated user ID (sub/name) when available, falling back to RemoteIpAddress
                var partitionKey = context.User.Identity?.IsAuthenticated == true
                    ? $"user:{context.User.FindFirst("sub")?.Value ?? context.User.Identity.Name ?? "unknown"}"
                    : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: partitionKey,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0,
                    });
            });
        });

		services.AddHealthChecks();

		services.AddProblemDetails(options =>
		{
			options.CustomizeProblemDetails = ctx =>
			{
				ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
				ctx.ProblemDetails.Extensions["timestamp"] = DateTime.UtcNow;
				ctx.ProblemDetails.Instance = $"{ctx.HttpContext.Request.Method} {ctx.HttpContext.Request.Path}";
			};
		});

		services.AddExceptionHandler<GlobalExceptionHandler>();

		services.AddHttpContextAccessor();

        services.AddMemoryCache(opts =>
        {
            opts.SizeLimit = 1024;
        });

		services.AddFusionCache()
			.TryWithAutoSetup()
			.WithOptions(opts =>
			{
				opts.DefaultEntryOptions = new FusionCacheEntryOptions
                {
                    Duration = TimeSpan.FromMinutes(2),
                    Size = 1,
                };
			})
			.AsHybridCache();

		services.AddValidators();

        services.AddSingleton<ProductMapper>();
        services.AddSingleton<BrandMapper>();

		services.AddMediator(opts => opts.ServiceLifetime = ServiceLifetime.Scoped);

		services.AddHeaderPropagation(options => options.Headers.Add("x-correlation-id"));

		return services;
	}

	public static void UseMyApi(this WebApplication app)
	{
		app.UseForwardedHeaders();

		app.UseRateLimiter();

		app.UseHeaderPropagation();

		app.MapDefaultEndpoints();

		app.MapGroup("api/v1/catalog/")
            .RequireRateLimiting(CatalogRateLimitPolicy)
			.MapCatalogApi();
	}
}
