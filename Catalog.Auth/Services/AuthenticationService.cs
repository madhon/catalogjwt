namespace Catalog.Auth.Services;

using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;

[RegisterScoped]
internal sealed partial class AuthenticationService : IAuthenticationService
{
    private readonly IJwtTokenService jwtTokenService;
    private readonly UserManager<ApplicationUser> userManager;
    private readonly TimeProvider timeProvider;
    private readonly AuthDbContext dbContext;
    private readonly ILogger<AuthenticationService> logger;

    private readonly int accessTokenMinutes;
    private readonly int refreshTokenDays;

    public AuthenticationService(
        IJwtTokenService jwtTokenService,
        UserManager<ApplicationUser> userManager,
        TimeProvider timeProvider,
        AuthDbContext dbContext,
        IOptions<JwtOptions> options,
        ILogger<AuthenticationService> logger)
    {
        ArgumentNullException.ThrowIfNull(jwtTokenService);
        ArgumentNullException.ThrowIfNull(userManager);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        this.jwtTokenService = jwtTokenService;
        this.userManager = userManager;
        this.timeProvider = timeProvider;
        this.dbContext = dbContext;
        this.logger = logger;

        accessTokenMinutes = options.Value.AccessTokenMinutes;
        refreshTokenDays = options.Value.RefreshTokenDays;
    }

    public async Task<ErrorOr<IdentityResult>> CreateUser(string email, string password, string fullName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            return Error.Failure("createuser.error", GenerateErrorString(createResult));
        }

        ct.ThrowIfCancellationRequested();

        var roleResult = await userManager.AddToRoleAsync(user, "read");
        if (!roleResult.Succeeded)
        {
            // optional: keep things atomic
            await userManager.DeleteAsync(user);
            return Error.Failure("createuser.error", GenerateErrorString(roleResult));
        }

        return roleResult;
    }

    private static string GenerateErrorString(IdentityResult result)
    {
        var errorString = new StringBuilder(capacity: 128);
        foreach (var error in result.Errors)
        {
            errorString.AppendLine(error.Description);
        }
        return errorString.ToString();
    }

    public async Task<ErrorOr<TokenResult>> Authenticate(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
        {
            return Errors.User.InvalidCredentials;
        }

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return Errors.User.InvalidCredentials;
        }

        if (!await userManager.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            await userManager.AccessFailedAsync(user).ConfigureAwait(false);
            return Errors.User.InvalidCredentials;
        }

        await userManager.ResetAccessFailedCountAsync(user).ConfigureAwait(false);

        var additionalClaims = GenerateClaims(user, email);
        var roles = await userManager.GetRolesAsync(user).ConfigureAwait(false);

        var result = jwtTokenService.CreateToken(additionalClaims, roles, accessTokenMinutes);
        var created = timeProvider.GetUtcNow().UtcDateTime;

        var rawRefresh = CreateRefreshToken();
        result.RefreshToken = rawRefresh;
        result.RefreshExpiresAt = created.AddDays(refreshTokenDays);

        var refreshToken = new RefreshToken
        {
            Token = RefreshTokenHasher.Hash(rawRefresh),
            UserId = user.Id,
            Created = created,
            Expires = result.RefreshExpiresAt,
        };

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync().ConfigureAwait(false);

        return result;
    }

    public async Task<ErrorOr<TokenResult>> Refresh(string rawRefreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return Errors.User.InvalidCredentials;
        }

        var presentedHash = RefreshTokenHasher.Hash(rawRefreshToken);
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync<ErrorOr<TokenResult>>(async () =>
        {
            dbContext.ChangeTracker.Clear();

            var now = timeProvider.GetUtcNow().UtcDateTime;
            var newRawRefresh = CreateRefreshToken();
            var newHash = RefreshTokenHasher.Hash(newRawRefresh);

            await using var tx = await dbContext.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            // Atomically claim the active token; SQL Server row lock ensures only ONE concurrent caller updates 1 row
            var claimed = await dbContext.RefreshTokens
                .Where(t => t.Token == presentedHash && t.Revoked == null && t.Expires > now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.Revoked, now)
                    .SetProperty(t => t.ReplacedByToken, newHash), ct)
                .ConfigureAwait(false);

            if (claimed == 0)
            {
                // Reuse detection: if the token exists and was already revoked, revoke all active tokens for this user
                var revokedOwner = await dbContext.RefreshTokens
                    .AsNoTracking()
                    .Where(t => t.Token == presentedHash && t.Revoked != null)
                    .Select(t => t.UserId)
                    .FirstOrDefaultAsync(ct)
                    .ConfigureAwait(false);

                if (revokedOwner is not null)
                {
                    var revokedCount = await dbContext.RefreshTokens
                        .Where(t => t.UserId == revokedOwner && t.Revoked == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(t => t.Revoked, now), ct)
                        .ConfigureAwait(false);

                    await tx.CommitAsync(ct).ConfigureAwait(false);
 
                    LogRefreshTokenReuseDetected(logger, revokedOwner, revokedCount);
                }
                else
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                }

                return Errors.User.InvalidCredentials;
            }

            var userId = await dbContext.RefreshTokens
                .AsNoTracking()
                .Where(t => t.Token == presentedHash)
                .Select(t => t.UserId)
                .SingleAsync(ct)
                .ConfigureAwait(false);

            var user = await userManager.FindByIdAsync(userId).ConfigureAwait(false);
            if (user is null || await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
            {
                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return Errors.User.InvalidCredentials;
            }

            var additionalClaims = GenerateClaims(user, user.Email!);
            var roles = await userManager.GetRolesAsync(user).ConfigureAwait(false);

            var result = jwtTokenService.CreateToken(additionalClaims, roles, accessTokenMinutes);
            result.RefreshToken = newRawRefresh;
            result.RefreshExpiresAt = now.AddDays(refreshTokenDays);

            var refreshToken = new RefreshToken
            {
                Token = newHash,
                UserId = user.Id,
                Created = now,
                Expires = result.RefreshExpiresAt,
            };

            dbContext.RefreshTokens.Add(refreshToken);
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            return result;
        }).ConfigureAwait(false);
    }

    private static Dictionary<string, object> GenerateClaims(ApplicationUser user, string email)
    {
        return new Dictionary<string, object>(capacity: 5, comparer: StringComparer.Ordinal)
        {
            { JwtRegisteredClaimNames.Sub, user.UserName! },
            { JwtClaimTypes.UserId, user.Id },
            { JwtRegisteredClaimNames.Email, email },
            { JwtClaimTypes.GrantType, "password" },
            { JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N") },
        };
    }

    public string CreateRefreshToken()
    {
        // A refresh token is just a large cryptographically-random value.
        // RandomNumberGenerator replaces the obsolete RNGCryptoServiceProvider.
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(randomBytes);
    }
    
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "Refresh token reuse detected for user {UserId}; revoked {RevokedCount} active refresh token(s).")]
    private static partial void LogRefreshTokenReuseDetected(
        ILogger<AuthenticationService> logger,
        string userId,
        int revokedCount);
}