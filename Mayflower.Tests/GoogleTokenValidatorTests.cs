using Api;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Mayflower.Tests;

public class GoogleTokenValidatorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not-a-jwt")]
    public async Task InvalidTokens_AreRejectedWithoutAnAuthenticatedIdentity(string token)
    {
        var handler = new GoogleTokenValidator();
        var result = await handler.ValidateTokenAsync(token, new TokenValidationParameters());

        Assert.False(result.IsValid);
        Assert.NotNull(result.Exception);
        Assert.Null(result.ClaimsIdentity);
    }
}
