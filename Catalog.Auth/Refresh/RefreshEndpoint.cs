namespace Catalog.Auth.Refresh;

internal static class RefreshEndpoint
{
    public static IEndpointRouteBuilder MapRefreshEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("auth/refresh", HandleRefresh)
            .AllowAnonymous()
            .WithName(nameof(HandleRefresh))
            .WithDescription("Refresh authentication token")
            .WithTags("Auth")
            .Accepts<RefreshRequest>("application/json")
            .Produces<RefreshResponse>(200, "application/json")
            .Produces<UnauthorizedHttpResult>()
            .Produces<ProblemHttpResult>()
            .ProducesValidationProblem()
            .RequireRateLimiting(RateLimiterPolicies.RlPolicy);

        return app;
    }

    private static async Task<Results<Ok<RefreshResponse>, ValidationProblem, ProblemHttpResult, UnauthorizedHttpResult>>
        HandleRefresh(
            RefreshRequest request,
            IValidator<RefreshRequest> validator,
            IAuthenticationService authenticationService,
            CancellationToken ct)
    {
        var validationResult = await validator.ValidateAsync(request, ct).ConfigureAwait(false);
        if (!validationResult.IsValid)
        {
            return TypedResults.ValidationProblem(validationResult.ToDictionary());
        }

        var refreshResult = await authenticationService.Refresh(request.RefreshToken, ct).ConfigureAwait(false);
        if (refreshResult.IsError)
        {
            return TypedResults.Unauthorized();
        }

        var response = new RefreshResponse
        {
            AccessToken = refreshResult.Value.Token,
            ExpiresIn = refreshResult.Value.ExpiresIn,
            RefreshToken = refreshResult.Value.RefreshToken,
            RefreshExpiresAt = refreshResult.Value.RefreshExpiresAt,
        };

        return TypedResults.Ok(response);
    }
}