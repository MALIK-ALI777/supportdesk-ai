using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SupportDesk.Api.Data;
using SupportDesk.Api.DTOs;
using SupportDesk.Api.Models;

namespace SupportDesk.Api.Services;

public record AuthResult(bool Succeeded, string? Error, AuthResponse? Response)
{
    public static AuthResult Fail(string error) => new(false, error, null);
    public static AuthResult Ok(AuthResponse response) => new(true, null, response);
}

public class AuthService
{
    private const string EmailTaken = "An account with this email already exists.";

    private readonly AppDbContext _db;
    private readonly JwtOptions _jwt;

    public AuthService(AppDbContext db, IOptions<JwtOptions> jwtOptions)
    {
        _db = db;
        _jwt = jwtOptions.Value;
    }

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var workspaceName = request.WorkspaceName?.Trim();
        var joinCode = request.JoinCode?.Trim().ToUpperInvariant();
        var creating = !string.IsNullOrEmpty(workspaceName);
        var joining = !string.IsNullOrEmpty(joinCode);
        if (creating == joining)
            return AuthResult.Fail("Enter either a new workspace name or an invite code.");

        var email = NormalizeEmail(request.Email);
        // Emails are unique across all workspaces, so look past the tenant filter.
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, cancellationToken))
            return AuthResult.Fail(EmailTaken);

        Tenant tenant;
        if (creating)
        {
            tenant = new Tenant { Name = workspaceName!, JoinCode = JoinCodes.Create() };
        }
        else
        {
            var existing = await _db.Tenants.FirstOrDefaultAsync(t => t.JoinCode == joinCode, cancellationToken);
            if (existing is null)
                return AuthResult.Fail("That invite code is not valid.");
            tenant = existing;
        }

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            // The person who creates a workspace runs it; everyone who joins
            // starts as a customer until an admin promotes them.
            Role = creating ? UserRole.Admin : UserRole.Customer,
            Tenant = tenant
        };
        if (!creating)
            user.TenantId = tenant.Id;

        _db.Users.Add(user);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two sign-ups with the same email at the same moment: the unique
            // index stops the second one.
            return AuthResult.Fail(EmailTaken);
        }

        return AuthResult.Ok(await IssueTokensAsync(user, tenant.Name, cancellationToken));
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        // Nobody is signed in yet, so these lookups cannot use the tenant filter.
        var user = await _db.Users
            .IgnoreQueryFilters()
            .Include(u => u.Tenant)
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || !user.IsActive ||
            !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return AuthResult.Fail("Invalid email or password.");
        }

        return AuthResult.Ok(await IssueTokensAsync(user, user.Tenant!.Name, cancellationToken));
    }

    public async Task<AuthResult> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(rawRefreshToken);
        var stored = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .Include(t => t.User).ThenInclude(u => u.Tenant)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (stored is null)
            return AuthResult.Fail("Invalid refresh token.");

        if (stored.IsRevoked)
        {
            // Reuse of a rotated/revoked token: revoke the whole family for safety.
            var activeTokens = await _db.RefreshTokens
                .IgnoreQueryFilters()
                .Where(t => t.UserId == stored.UserId && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
                token.RevokedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            return AuthResult.Fail("Refresh token reuse detected. Please log in again.");
        }

        if (stored.IsExpired || !stored.User.IsActive)
            return AuthResult.Fail("Refresh token has expired. Please log in again.");

        var response = await IssueTokensAsync(
            stored.User, stored.User.Tenant!.Name, cancellationToken, saveChanges: false);

        stored.RevokedAtUtc = DateTime.UtcNow;
        stored.ReplacedByTokenHash = HashToken(response.RefreshToken);
        await _db.SaveChangesAsync(cancellationToken);

        return AuthResult.Ok(response);
    }

    public async Task<bool> LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(rawRefreshToken);
        var stored = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (stored is null || stored.IsRevoked)
            return false;

        stored.RevokedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserResponse?> GetUserAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users
            .Include(u => u.Tenant)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? null : ToResponse(user, user.Tenant!.Name);
    }

    private async Task<AuthResponse> IssueTokensAsync(
        User user,
        string workspaceName,
        CancellationToken cancellationToken,
        bool saveChanges = true)
    {
        var (accessToken, expiresAtUtc) = CreateAccessToken(user);
        var rawRefreshToken = CreateRefreshToken();

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(rawRefreshToken),
            ExpiresAtUtc = DateTime.UtcNow.AddDays(_jwt.RefreshTokenDays)
        });

        if (saveChanges)
            await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            accessToken, rawRefreshToken, expiresAtUtc, ToResponse(user, workspaceName));
    }

    private (string Token, DateTime ExpiresAtUtc) CreateAccessToken(User user)
    {
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(TenantClaims.TenantId, user.TenantId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }

    private static string CreateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashToken(string rawToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hash);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static UserResponse ToResponse(User user, string workspaceName) =>
        new(user.Id, user.FullName, user.Email, user.Role.ToString(), user.TenantId, workspaceName);
}
