using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using YomiGassen.Contracts;

namespace YomiGassen.Server.Identity;

/// <summary>Emite los tokens firmados que identifican a los invitados.</summary>
public sealed class GuestTokens
{
    private const string Issuer = "yomi-gassen";
    private const int MinKeyBytes = 32;
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

    private readonly SymmetricSecurityKey _key;
    private readonly TimeProvider _time;

    public GuestTokens(IConfiguration configuration, TimeProvider time, ILogger<GuestTokens> logger)
    {
        _time = time;
        var configured = configuration["Auth:SigningKey"];
        if (string.IsNullOrEmpty(configured))
        {
            logger.LogWarning("Falta Auth:SigningKey: se usa una clave temporal y los invitados perderán su identidad al reiniciar.");
            _key = new(RandomNumberGenerator.GetBytes(MinKeyBytes));
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(configured);
        if (bytes.Length < MinKeyBytes)
        {
            throw new InvalidOperationException($"Auth:SigningKey debe tener al menos {MinKeyBytes} bytes.");
        }

        _key = new(bytes);
    }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidIssuer = Issuer,
        ValidateAudience = false,
        IssuerSigningKey = _key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
    };

    public GuestSession Issue()
    {
        var playerId = Guid.NewGuid();
        var now = _time.GetUtcNow().UtcDateTime;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, playerId.ToString())]),
            NotBefore = now,
            IssuedAt = now,
            Expires = now + Lifetime,
            SigningCredentials = new(_key, SecurityAlgorithms.HmacSha256),
        });
        return new(playerId, token);
    }

    public static Guid PlayerIdOf(ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
