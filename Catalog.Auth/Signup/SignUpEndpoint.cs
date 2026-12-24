namespace Catalog.Auth.Signup;

internal sealed class SignUpEndpointLoggerCategory;

internal static partial class SignUpEndpoint
{
    public static IEndpointRouteBuilder MapSignUpEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("auth/signup", HandleSignup)
            .AllowAnonymous()
            .WithName(nameof(HandleSignup))
            .WithDescription("Sign Up to API")
            .WithTags("Auth")
            .Accepts<SignupRequest>("application/json")
            .Produces<SignupResponse>(200, "application/json")
            .ProducesValidationProblem()
            .RequireRateLimiting(RateLimiterPolicies.RlPolicy);

        return app;
    }

    private static async Task<Results<Ok<SignupResponse>, ValidationProblem, ProblemHttpResult>> HandleSignup(SignupRequest request,
        IValidator<SignupRequest> signupValidator,
        IAuthenticationService authenticationService,
        ILogger<SignUpEndpointLoggerCategory> logger,
        CancellationToken ct)
    {
        var validationResult = await signupValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            return TypedResults.ValidationProblem(validationResult.ToDictionary());
        }

        LogUserSignup(logger, request.Email);

        var result = await authenticationService.CreateUser(request.Email, request.Password, request.Fullname, ct);

        return result.IsError
            ? TypedResults.Problem(
                detail: result.Errors[0].Description,
                statusCode: 400,
                title: "Error Creating User")
            : TypedResults.Ok(new SignupResponse(Success: true, "User created successfully"));

    }

    [LoggerMessage(0, LogLevel.Information, "User Signed Up {userName}")]
    private static partial void LogUserSignup(ILogger<SignUpEndpointLoggerCategory> logger, string userName);
}