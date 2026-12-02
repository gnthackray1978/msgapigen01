#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;

namespace Api.DriveExports;

public sealed class DriveExportOptions
{
    public string WebsiteClientId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string RedirectUri { get; set; } = "";
    public string ReturnUri { get; set; } = "";
    public string ExpectedDriveEmail { get; set; } = "";
    public string FolderName { get; set; } = "MayflowerMewsings Exports";
    public string DataDirectory { get; set; } = "";
    public List<ExportOwner> Owners { get; set; } = new();

    public bool Configured => !string.IsNullOrWhiteSpace(WebsiteClientId)
        && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(ExpectedDriveEmail)
        && ValidWebUri(RedirectUri) && ValidWebUri(ReturnUri) && Owners.Count > 0;

    public static bool ValidWebUri(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback));

    public ExportIdentity Resolve(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst("sub")?.Value;
        var email = principal.FindFirst(ClaimTypes.Email)?.Value;
        if (principal.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(subject)
            || principal.FindFirst("email_verified")?.Value != "true")
            throw new ExportException("Sign in to MayflowerMewsings before exporting.", 401);
        var owners = Owners.Where(o => o.UserId >= 0
            && !string.IsNullOrWhiteSpace(o.Email) && string.Equals(o.Email, email, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(o.GoogleSubject) || o.GoogleSubject == subject)).ToList();
        if (owners.Count != 1) throw new ExportException("Export access is not configured for this website account.", 403);
        return new ExportIdentity(subject!, owners[0].UserId);
    }
}

public sealed class ExportOwner
{
    public string Email { get; set; } = "";
    public string GoogleSubject { get; set; } = "";
    public int UserId { get; set; }
}

public record ExportIdentity(string Subject, int UserId);
public record DriveConnection(string Owner, int UserId, string DriveSubject, string Email,
    string ProtectedRefreshToken, string FolderId, string FolderUrl, string Version);
public record OAuthPending(string Owner, int UserId, string Verifier, DateTimeOffset ExpiresAt);
public record GoogleTokens(string AccessToken, string RefreshToken);
public record DriveAccount(string Subject, string Email);
public record DriveFile(string Id, string Url, long Size, string[] Parents);
public record DriveCsv(string Id, string Name, byte[] Content);

public sealed class DriveExportJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Owner { get; set; } = "";
    public int UserId { get; set; }
    public Guid RequestId { get; set; }
    public string ConnectionVersion { get; set; } = "";
    public string FolderId { get; set; } = "";
    public string Status { get; set; } = "queued";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SnapshotAt { get; set; }
    public long Rows { get; set; }
    public long Bytes { get; set; }
    public string FileName { get; set; } = "";
    public string? FileId { get; set; }
    public string? FileUrl { get; set; }
    public string? MetadataUrl { get; set; }
    public string? ProtectedUploadSession { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public object PublicView() => new { Id, Status, CreatedAt, Rows, Bytes, FileName, FileUrl, MetadataUrl, Error, CompletedAt };
}

public sealed class ExportException : Exception
{
    public int StatusCode { get; }
    public ExportException(string message, int statusCode = 400) : base(message) => StatusCode = statusCode;
}
