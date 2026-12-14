using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TourV.Application.Abstractions;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Identity;

public static class TourVClaims
{
    public const string UserId = JwtRegisteredClaimNames.Sub;
    public const string Email = JwtRegisteredClaimNames.Email;
    public const string Name = "name";
    public const string Role = "role";
}

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _clock;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock)
    {
        _options = options.Value;
        _clock = clock;
        _credentials = new SigningCredentials(CreateSigningKey(_options), SecurityAlgorithms.HmacSha256);
    }

    /// <summary>HS256 needs at least 256 bits of key. Fail early with a clear message instead of a cryptic one.</summary>
    public static SymmetricSecurityKey CreateSigningKey(JwtOptions options)
    {
        if (Encoding.UTF8.GetByteCount(options.Key) < 32)
            throw new InvalidOperationException(
                "Jwt:Key is missing or shorter than 32 bytes. Set it with: dotnet user-secrets set \"Jwt:Key\" \"<random 64 chars>\"");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
    }

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user, IEnumerable<string> roles)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(TourVClaims.UserId, user.Id.ToString()),
            new(TourVClaims.Email, user.Email ?? string.Empty),
            new(TourVClaims.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        claims.AddRange(roles.Select(r => new Claim(TourVClaims.Role, r)));

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = _credentials,
        });
        return (token, expires);
    }
}
