using Google.Apis.Auth;
using Microsoft.IdentityModel.Tokens;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Api;

public class GoogleTokenValidator : TokenHandler
{
    public override async Task<TokenValidationResult> ValidateTokenAsync(
        string securityToken, TokenValidationParameters validationParameters)
    {
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(securityToken,
                new GoogleJsonWebSignature.ValidationSettings());

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, payload.Name ?? string.Empty),
                new Claim(ClaimTypes.Name, payload.Name ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.FamilyName, payload.FamilyName ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.GivenName, payload.GivenName ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Email, payload.Email ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Sub, payload.Subject),
                new Claim(JwtRegisteredClaimNames.Iss, payload.Issuer)
            };

            return new TokenValidationResult
            {
                IsValid = true,
                SecurityToken = new JwtSecurityToken(securityToken),
                ClaimsIdentity = new ClaimsIdentity(claims, "Password")
            };
        }
        catch (Exception exception)
        {
            return new TokenValidationResult { IsValid = false, Exception = exception };
        }
    }
}
