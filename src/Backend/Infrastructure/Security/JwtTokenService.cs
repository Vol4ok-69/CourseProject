using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace NetScope.Backend.Infrastructure.Security;

public class JwtTokenService(IConfiguration configuration) : ITokenService
{
    public string GenerateToken(User user)
    {
        var key = configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Секретный ключ JWT не настроен.");

        var issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Издатель токена JWT (issuer) не настроен.");

        var audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Аудитория токена JWT (audience) не настроена.");

        var expirationHours = 72d;
        var expirationHoursRaw = configuration["Jwt:ExpirationHours"];
        if (!string.IsNullOrWhiteSpace(expirationHoursRaw))
        {
            if (!double.TryParse(expirationHoursRaw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out expirationHours) ||
                !double.IsFinite(expirationHours) ||
                expirationHours <= 0)
            {
                throw new InvalidOperationException("Срок действия JWT (Jwt:ExpirationHours) должен быть конечным положительным числом.");
            }
        }

        var now = DateTime.UtcNow;
        var issuedAtUnix = new DateTimeOffset(now).ToUnixTimeSeconds();

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
            new Claim(ClaimTypes.Role, user.Role.Name),
            new Claim(JwtRegisteredClaimNames.Iat, issuedAtUnix.ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64)
        };

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken
        (
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: now,
            expires: now.AddHours(expirationHours),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
