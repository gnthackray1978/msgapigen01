#nullable enable
using System;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace Api.DriveExports;

public static class ExportRegistration
{
    public const string Scheme = "DriveExportSite";
    public static void AddDriveExports(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        var options = new DriveExportOptions(); configuration.GetSection("DriveExport").Bind(options);
        options.DataDirectory = Path.GetFullPath(string.IsNullOrEmpty(options.DataDirectory)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "DriveExports") : options.DataDirectory);
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (options.DataDirectory.Equals(webRoot, StringComparison.OrdinalIgnoreCase)
            || options.DataDirectory.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("DriveExport DataDirectory must be outside wwwroot.");
        var keys = Directory.CreateDirectory(Path.Combine(options.DataDirectory, "keys"));
        var protection = services.AddDataProtection().SetApplicationName("MSGAPI.DriveExports").PersistKeysToFileSystem(keys);
        if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
        services.AddSingleton(options);
        services.AddSingleton<ExportStore>();
        services.AddHttpClient<IExportDrive, GoogleDriveGateway>(http => http.Timeout = TimeSpan.FromMinutes(2))
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton<DriveExportService>();
        services.AddSingleton<IPersonSnapshotSource, SqlPersonSnapshotSource>();
        services.AddSingleton<IDuplicatePreviewSource, SqlDuplicatePreviewSource>();
        services.AddSingleton<DuplicatePreviewService>();
        services.AddSingleton<IDuplicateListStore, SqlDuplicateListStore>();
        services.AddSingleton<DuplicateImportService>();
        services.AddHostedService<DriveExportWorker>();
        services.AddAuthentication().AddJwtBearer(Scheme, bearer =>
        {
            bearer.MapInboundClaims = false;
            bearer.TokenHandlers.Clear(); bearer.TokenHandlers.Add(new ExportSiteTokenValidator(options));
        });
        // OAuth authorization codes arrive in the callback query string; omit full request-URL logs.
        services.AddLogging(logging => logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning));
    }
}

public sealed class ExportSiteTokenValidator : TokenHandler
{
    private readonly DriveExportOptions _options;
    public ExportSiteTokenValidator(DriveExportOptions options) => _options = options;
    public override async Task<TokenValidationResult> ValidateTokenAsync(string token, TokenValidationParameters parameters)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_options.WebsiteClientId)) throw new InvalidOperationException("Export website audience is not configured.");
            var payload = await GoogleJsonWebSignature.ValidateAsync(token,
                new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { _options.WebsiteClientId } });
            if (!payload.EmailVerified) throw new InvalidOperationException("Verified website email is required.");
            return new TokenValidationResult { IsValid = true, SecurityToken = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(token),
                ClaimsIdentity = new ClaimsIdentity(new[] { new Claim("sub", payload.Subject),
                    new Claim(ClaimTypes.Email, payload.Email), new Claim("email_verified", "true") }, ExportRegistration.Scheme) };
        }
        catch (Exception error) { return new TokenValidationResult { IsValid = false, Exception = error }; }
    }
}
