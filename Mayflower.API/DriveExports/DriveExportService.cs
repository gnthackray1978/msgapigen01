#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Api.DriveExports;

public sealed class DriveExportService
{
    private readonly DriveExportOptions _options;
    private readonly ExportStore _store;
    private readonly IExportDrive _drive;
    private readonly IDataProtector _protector;
    public DriveExportService(DriveExportOptions options, ExportStore store, IExportDrive drive, IDataProtectionProvider protection)
    { _options = options; _store = store; _drive = drive; _protector = protection.CreateProtector("MSGAPI.DriveExports.v1"); }

    public void RequireConfigured()
    {
        if (!_options.Configured) throw new ExportException("Drive export needs Google Cloud and website-owner configuration. See docs/DriveExportSetup.md.", 503);
    }
    public string Start(ExportIdentity owner)
    {
        RequireConfigured();
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var pending = new OAuthPending(owner.Subject, owner.UserId, verifier, DateTimeOffset.UtcNow.AddMinutes(10));
        _store.SaveOAuth(state, _protector.Protect(JsonSerializer.Serialize(pending)), pending.ExpiresAt);
        return QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth", new Dictionary<string, string?> {
            ["client_id"] = _options.ClientId, ["redirect_uri"] = _options.RedirectUri,
            ["response_type"] = "code", ["scope"] = "openid email https://www.googleapis.com/auth/drive.file",
            ["access_type"] = "offline", ["prompt"] = "select_account consent", ["state"] = state,
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = "S256", ["login_hint"] = _options.ExpectedDriveEmail
        });
    }
    public async Task Finish(string state, string? code, CancellationToken ct)
    {
        RequireConfigured();
        var protectedPending = _store.ConsumeOAuth(state);
        if (protectedPending == null) throw new ExportException("Drive connection expired or was already used. Connect again.");
        var pending = JsonSerializer.Deserialize<OAuthPending>(_protector.Unprotect(protectedPending))!;
        if (pending.ExpiresAt < DateTimeOffset.UtcNow || string.IsNullOrWhiteSpace(code))
            throw new ExportException("Drive authorization was cancelled or expired.");
        var tokens = await _drive.Exchange(code, pending.Verifier, ct);
        var account = await _drive.Account(tokens.AccessToken, ct);
        var previous = _store.Connection(pending.Owner);
        var refresh = tokens.RefreshToken;
        if (string.IsNullOrEmpty(refresh) && previous?.DriveSubject == account.Subject)
            refresh = _protector.Unprotect(previous.ProtectedRefreshToken);
        if (string.IsNullOrEmpty(refresh)) throw new ExportException("Google did not grant persistent access. Reconnect export Drive and grant access.");
        var folder = await _drive.Folder(tokens.AccessToken, ct);
        _store.SaveConnection(new DriveConnection(pending.Owner, pending.UserId, account.Subject, account.Email,
            _protector.Protect(refresh), folder.Id, folder.Url, Guid.NewGuid().ToString("N")));
    }
    public DriveExportJob Queue(ExportIdentity owner, Guid requestId, string? expectedConnection = null)
    {
        RequireConfigured();
        if (requestId == Guid.Empty) throw new ExportException("An export request identifier is required.");
        var connection = _store.Connection(owner.Subject);
        if (connection == null || connection.UserId != owner.UserId) throw new ExportException("Connect the genealogy export Drive first.", 409);
        if (expectedConnection != null && expectedConnection != connection.Version)
            throw new ExportException("The export account changed. Refresh the connection before exporting.", 409);
        return _store.Queue(owner, connection, requestId);
    }
    private DriveConnection Current(DriveExportJob job)
    {
        var connection = _store.Connection(job.Owner);
        if (connection == null || connection.Version != job.ConnectionVersion || connection.UserId != job.UserId)
            throw new ExportException("The export Drive connection changed or was disconnected. Start a new export.");
        return connection;
    }
    private DriveConnection DuplicateConnection(ExportIdentity owner, string connectionId)
    {
        RequireConfigured();
        var value = _store.Connection(owner.Subject);
        if (value == null || value.UserId != owner.UserId || string.IsNullOrEmpty(connectionId) || value.Version != connectionId)
            throw new ExportException("The export Drive connection changed or was disconnected. Refresh it before using duplicate results.", 409);
        return value;
    }
    public async Task<DriveCsv> ReadDuplicateCsv(ExportIdentity owner, string connectionId, string fileId, CancellationToken ct)
    {
        var connection = DuplicateConnection(owner, connectionId);
        var token = await _drive.Refresh(_protector.Unprotect(connection.ProtectedRefreshToken), ct);
        DuplicateConnection(owner, connectionId);
        var csv = await _drive.ReadCsv(token, connection.FolderId, fileId, ct);
        DuplicateConnection(owner, connectionId);
        return csv;
    }
    public void VerifyDuplicateConnection(ExportIdentity owner, string connectionId) => DuplicateConnection(owner, connectionId);
    public async Task<DriveFile> CreateDuplicateSample(ExportIdentity owner, string connectionId, Guid requestId, CancellationToken ct)
        => await CreateDuplicateFile(owner, connectionId, requestId, true, ct);
    public async Task<DriveFile> CreateDuplicateFile(ExportIdentity owner, string connectionId, Guid requestId, bool sample, CancellationToken ct)
    {
        if (requestId == Guid.Empty) throw new ExportException("A results-file request identifier is required.");
        var connection = DuplicateConnection(owner, connectionId);
        var token = await _drive.Refresh(_protector.Unprotect(connection.ProtectedRefreshToken), ct);
        var path = Path.Combine(_store.DirectoryPath, $"duplicate-template-{Guid.NewGuid():N}.csv");
        try
        {
            await File.WriteAllTextAsync(path, "ReportType,GroupId,PersonRowId\r\n", new UTF8Encoding(false), ct);
            var date = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
            var file = await _drive.Upload(token, connection.FolderId, requestId, sample ? "duplicate-sample" : "duplicate-results",
                $"DuplicateSuggestions_{(sample ? "SAMPLE_" : "")}{date:yyyy-MM-dd_HH-mm-ss}_{requestId:N}.csv", "text/csv", path,
                null, _ => { }, () => DuplicateConnection(owner, connectionId), ct);
            DuplicateConnection(owner, connectionId);
            return file;
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    public async Task Run(DriveExportJob job, IPersonSnapshotSource source, CancellationToken ct)
    {
        var csvPath = _store.CsvPath(job.Id);
        var partPath = csvPath + ".part";
        var metadataPath = csvPath + ".metadata.json";
        try
        {
            var connection = Current(job);
            if (job.Bytes == 0 || !File.Exists(csvPath) || new FileInfo(csvPath).Length != job.Bytes)
            {
                // A saved upload session cannot refer to regenerated bytes.
                if (job.ProtectedUploadSession != null) throw new ExportException("The saved export file is missing. Start a new export.");
                job.SnapshotAt = DateTimeOffset.UtcNow;
                await using (var output = File.Create(partPath)) job.Rows = await PersonSnapshot.WriteAsync(output, source.Rows(job.UserId, ct), ct);
                File.Move(partPath, csvPath, overwrite: true);
                job.Bytes = new FileInfo(csvPath).Length; _store.Save(job);
            }
            job.Status = "uploading"; _store.Save(job);
            var token = await _drive.Refresh(_protector.Unprotect(connection.ProtectedRefreshToken), ct);
            var csv = await _drive.Upload(token, job.FolderId, job.Id, "people", job.FileName, "text/csv", csvPath,
                job.ProtectedUploadSession == null ? null : _protector.Unprotect(job.ProtectedUploadSession),
                session => { job.ProtectedUploadSession = session == null ? null : _protector.Protect(session); _store.Save(job); },
                () => Current(job), ct);
            job.FileId = csv.Id; job.FileUrl = csv.Url; job.ProtectedUploadSession = null; _store.Save(job);
            await File.WriteAllTextAsync(metadataPath, JsonSerializer.Serialize(PersonSnapshot.Metadata(job), new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false), ct);
            var metadata = await _drive.Upload(token, job.FolderId, job.Id, "metadata", job.FileName.Replace(".csv", ".metadata.json"),
                "application/json", metadataPath, null, _ => { }, () => Current(job), ct);
            job.MetadataUrl = metadata.Url; job.Status = "completed"; job.CompletedAt = DateTimeOffset.UtcNow;
            _store.Save(job);
        }
        finally
        {
            // Retain a completed snapshot only while a shutdown/restart needs it for resumable recovery.
            if (job.Status is "completed" or "failed")
                foreach (var path in new[] { csvPath, partPath, metadataPath }) if (File.Exists(path)) File.Delete(path);
        }
    }
    public void Fail(DriveExportJob job, string message)
    {
        job.Status = "failed"; job.Error = message; job.ProtectedUploadSession = null; _store.Save(job);
        foreach (var path in new[] { _store.CsvPath(job.Id), _store.CsvPath(job.Id) + ".part", _store.CsvPath(job.Id) + ".metadata.json" })
            if (File.Exists(path)) File.Delete(path);
    }
}

public sealed class DriveExportWorker : BackgroundService
{
    private readonly ExportStore _store;
    private readonly DriveExportService _service;
    private readonly IPersonSnapshotSource _source;
    private readonly DriveExportOptions _options;
    private readonly ILogger<DriveExportWorker> _logger;
    public DriveExportWorker(ExportStore store, DriveExportService service, IPersonSnapshotSource source, ILogger<DriveExportWorker> logger, DriveExportOptions options)
    { _store = store; _service = service; _source = source; _logger = logger; _options = options; }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Configured) return;
        using var workerLease = new FileStream(Path.Combine(_store.DirectoryPath, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        _store.Recover();
        while (!stoppingToken.IsCancellationRequested)
        {
            var job = _store.Claim();
            if (job == null) { await Task.Delay(1000, stoppingToken); continue; }
            try { await _service.Run(job, _source, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error)
            {
                // Do not log OAuth responses, upload-session URLs, tokens or database connection strings.
                _logger.LogWarning("Drive export {ExportId} failed ({ErrorType}).", job.Id, error.GetType().Name);
                _service.Fail(job, error is ExportException safe ? safe.Message : "Export failed. Check export setup or reconnect Drive, then retry.");
            }
        }
    }
}
