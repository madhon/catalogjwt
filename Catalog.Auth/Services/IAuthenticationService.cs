namespace Catalog.Auth.Services;

using ErrorOr;

internal interface IAuthenticationService
{
    Task<ErrorOr<IdentityResult>> CreateUser(string email, string password, string fullName, CancellationToken ct);
    Task<ErrorOr<TokenResult>> Authenticate(string email, string password);
    Task<ErrorOr<TokenResult>> Refresh(string rawRefreshToken, CancellationToken ct);
    string CreateRefreshToken();
}