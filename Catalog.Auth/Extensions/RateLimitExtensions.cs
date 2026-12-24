namespace Catalog.Auth;

using System.Threading.RateLimiting;

internal static class RateLimitExtensions
{
    private const long Argon2MemoryPerRequestBytes = 64L * 1024 * 1024; // 64 MiB (Interactive)

	internal static IServiceCollection AddMyRateLimter(this IServiceCollection services)
	{
        // Reserve ~50% of container memory for runtime/overhead; clamp to sensible bounds
        var availableBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var maxConcurrentAuth = Math.Clamp((int)((availableBytes / 2) / Argon2MemoryPerRequestBytes), 2, 16);
        
        services.AddRateLimiter(opts =>
        {
            opts.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            
            // Concurrency limiter scoped to auth endpoints (protects against 64 MiB Argon2id OOM)
            opts.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var path = context.Request.Path;
                if (path.StartsWithSegments("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWithSegments("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWithSegments("/api/v1/auth/signup", StringComparison.OrdinalIgnoreCase))
                {
                    return RateLimitPartition.GetConcurrencyLimiter(
                        partitionKey: "auth-concurrency",
                        factory: _ => new ConcurrencyLimiterOptions
                        {
                            PermitLimit = maxConcurrentAuth,
                            QueueLimit = 0,
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        });
                }
                return RateLimitPartition.GetNoLimiter("unlimited");
            });

            // Per-IP fixed-window limiter (replaces spoofable Host-header partitioning)
            opts.AddPolicy(RateLimiterPolicies.RlPolicy, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: ip,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 5,
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        Window = TimeSpan.FromMinutes(1),
                    });
            });
        });
        return services;
	}

	internal static IApplicationBuilder UseMyRateLimiter(this IApplicationBuilder app)
	{
		app.UseRateLimiter();
		return app;
	}
}