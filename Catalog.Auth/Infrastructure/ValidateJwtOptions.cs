namespace Catalog.Auth.Infrastructure;

using Microsoft.Extensions.Options;

internal sealed class ValidateJwtOptions : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<string> failures = [];

        if (string.IsNullOrWhiteSpace(options.Issuer) ||
            string.Equals(options.Issuer, "Use Secrets", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("JwtOptions.Issuer must be configured with a non-placeholder value.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience) ||
            string.Equals(options.Audience, "Use Secrets", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("JwtOptions.Audience must be configured with a non-placeholder value.");
        }

        if (string.IsNullOrWhiteSpace(options.PrivateKeyPem) ||
            !options.PrivateKeyPem.Contains("BEGIN", StringComparison.Ordinal) ||
            !options.PrivateKeyPem.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            failures.Add("JwtOptions.PrivateKeyPem must be a valid PEM-encoded private key.");
        }

        if (options.AccessTokenMinutes <= 0)
        {
            failures.Add("JwtOptions.AccessTokenMinutes must be greater than 0.");
        }

        if (options.RefreshTokenDays <= 0)
        {
            failures.Add("JwtOptions.RefreshTokenDays must be greater than 0.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
