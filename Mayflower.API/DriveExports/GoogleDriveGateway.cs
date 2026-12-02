#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Api.DriveExports;

public interface IExportDrive
{
    Task<GoogleTokens> Exchange(string code, string verifier, CancellationToken ct);
    Task<string> Refresh(string refreshToken, CancellationToken ct);
    Task<DriveAccount> Account(string token, CancellationToken ct);
    Task<DriveFile> Folder(string token, CancellationToken ct);
    Task<DriveCsv> ReadCsv(string token, string folder, string fileId, CancellationToken ct);
    Task<DriveFile> Upload(string token, string folder, Guid jobId, string artifact, string name, string mime,
        string path, string? session, Action<string?> checkpoint, Action verifyConnection, CancellationToken ct);
}

public sealed class GoogleDriveGateway : IExportDrive
{
    private readonly HttpClient _http;
    private readonly DriveExportOptions _options;
    public GoogleDriveGateway(HttpClient http, DriveExportOptions options) { _http = http; _options = options; }

    private static void Check(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new ExportException("Google Drive access was denied or expired. Reconnect export Drive.");
        throw new ExportException("Google Drive could not complete the request. Retry the export or reconnect Drive.", 502);
    }
    private async Task<JsonDocument> Json(HttpMethod method, string uri, string token, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await _http.SendAsync(request, ct); Check(response);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }
    private async Task<JsonDocument> Token(CancellationToken ct, params (string, string)[] values)
    {
        using var body = new FormUrlEncodedContent(values.Select(v => new System.Collections.Generic.KeyValuePair<string, string>(v.Item1, v.Item2)));
        using var response = await _http.PostAsync("https://oauth2.googleapis.com/token", body, ct);
        if (!response.IsSuccessStatusCode) throw new ExportException("Google authorization expired or was rejected. Reconnect export Drive.");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }
    public async Task<GoogleTokens> Exchange(string code, string verifier, CancellationToken ct)
    {
        using var json = await Token(ct, ("grant_type", "authorization_code"), ("code", code), ("code_verifier", verifier),
            ("client_id", _options.ClientId), ("client_secret", _options.ClientSecret), ("redirect_uri", _options.RedirectUri));
        return new GoogleTokens(json.RootElement.GetProperty("access_token").GetString()!,
            json.RootElement.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString()! : "");
    }
    public async Task<string> Refresh(string refreshToken, CancellationToken ct)
    {
        using var json = await Token(ct, ("grant_type", "refresh_token"), ("refresh_token", refreshToken),
            ("client_id", _options.ClientId), ("client_secret", _options.ClientSecret));
        return json.RootElement.GetProperty("access_token").GetString()!;
    }
    public async Task<DriveAccount> Account(string token, CancellationToken ct)
    {
        using var json = await Json(HttpMethod.Get, "https://openidconnect.googleapis.com/v1/userinfo", token, null, ct);
        var account = json.RootElement;
        if (!account.TryGetProperty("email_verified", out var verified) || !verified.GetBoolean())
            throw new ExportException("Google did not verify the destination account email.");
        var email = account.GetProperty("email").GetString()!;
        if (!string.IsNullOrWhiteSpace(_options.ExpectedDriveEmail)
            && !string.Equals(email, _options.ExpectedDriveEmail, StringComparison.OrdinalIgnoreCase))
            throw new ExportException("Choose the configured genealogy account when connecting export Drive.");
        return new DriveAccount(account.GetProperty("sub").GetString()!, email);
    }

    private static string Q(string text) => text.Replace("\\", "\\\\").Replace("'", "\\'");
    private const string Fields = "id,webViewLink,size,parents";
    private static DriveFile File(JsonElement json) => new(json.GetProperty("id").GetString()!,
        json.TryGetProperty("webViewLink", out var link) ? link.GetString() ?? "" : "",
        json.TryGetProperty("size", out var size) ? long.Parse(size.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : 0,
        json.TryGetProperty("parents", out var parents) ? parents.EnumerateArray().Select(p => p.GetString()!).ToArray() : Array.Empty<string>());
    private async Task<DriveFile> GetFile(string token, string id, CancellationToken ct)
    {
        using var json = await Json(HttpMethod.Get, $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(id)}?fields={Fields}", token, null, ct);
        return File(json.RootElement);
    }
    private async Task<DriveFile?> Find(string token, string query, CancellationToken ct)
    {
        using var json = await Json(HttpMethod.Get, "https://www.googleapis.com/drive/v3/files?pageSize=1&fields=files(" + Fields
            + ")&q=" + Uri.EscapeDataString("trashed=false and (" + query + ")"), token, null, ct);
        return json.RootElement.GetProperty("files").EnumerateArray().Select(File).FirstOrDefault();
    }
    public async Task<DriveFile> Folder(string token, CancellationToken ct)
    {
        var existing = await Find(token, "mimeType='application/vnd.google-apps.folder' and appProperties has { key='msgapiKind' and value='exportsFolder' }", ct);
        if (existing != null) return existing;
        using var json = await Json(HttpMethod.Post, "https://www.googleapis.com/drive/v3/files?fields=" + Fields, token,
            new { name = _options.FolderName, mimeType = "application/vnd.google-apps.folder", appProperties = new { msgapiKind = "exportsFolder" } }, ct);
        return File(json.RootElement);
    }

    public async Task<DriveCsv> ReadCsv(string token, string folder, string fileId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(fileId) || fileId.Length > 200
            || fileId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new ExportException("Choose a valid Drive CSV file.");
        var endpoint = $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(fileId)}";
        using var metadataRequest = new HttpRequestMessage(HttpMethod.Get,
            endpoint + "?fields=id,name,mimeType,size,parents,trashed");
        metadataRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var metadataResponse = await _http.SendAsync(metadataRequest, ct);
        if (metadataResponse.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            throw new ExportException("MSGAPI cannot access this CSV. Use a results file created by MSGAPI or grant this app access through a Google file picker.", 403);
        Check(metadataResponse);
        using var metadata = JsonDocument.Parse(await metadataResponse.Content.ReadAsStringAsync(ct));
        var root = metadata.RootElement;
        if ((root.TryGetProperty("trashed", out var trashed) && trashed.GetBoolean())
            || !root.TryGetProperty("parents", out var parents)
            || !parents.EnumerateArray().Any(p => p.GetString() == folder))
            throw new ExportException("Choose a CSV in your connected genealogy exports folder.");
        var name = root.GetProperty("name").GetString() ?? "";
        var mime = root.GetProperty("mimeType").GetString() ?? "";
        if (!name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            || mime.StartsWith("application/vnd.google-apps.", StringComparison.Ordinal))
            throw new ExportException("Choose an uploaded CSV file, rather than a Google Sheet or shortcut.");
        if (!root.TryGetProperty("size", out var size) || !long.TryParse(size.GetString(), out var length)
            || length <= 0 || length > DuplicatePreviewCsv.MaxBytes)
            throw new ExportException("The CSV must contain data and be no larger than 10 MB.");

        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint + "?alt=media");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        Check(response);
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) != 0)
        {
            if (output.Length + read > DuplicatePreviewCsv.MaxBytes)
                throw new ExportException("The CSV is larger than 10 MB.");
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (output.Length != length) throw new ExportException("The CSV changed while being read. Preview it again.", 409);
        return new DriveCsv(fileId, name, output.ToArray());
    }
    public static bool ValidSession(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var value)
        && value.Scheme == "https" && (value.Host == "www.googleapis.com" || value.Host == "content.googleapis.com")
        && value.AbsolutePath.StartsWith("/upload/drive/", StringComparison.Ordinal);

    private async Task<string> Begin(string token, string folder, Guid jobId, string artifact, string name, string mime, long length, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable&fields=" + Fields);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Upload-Content-Type", mime);
        request.Headers.Add("X-Upload-Content-Length", length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Content = JsonContent.Create(new { name, parents = new[] { folder },
            appProperties = new { msgapiExportId = jobId.ToString("N"), msgapiArtifact = artifact } });
        using var response = await _http.SendAsync(request, ct); Check(response);
        var session = response.Headers.Location?.AbsoluteUri;
        if (session == null || !ValidSession(session)) throw new ExportException("Google returned an invalid upload session.", 502);
        return session;
    }
    private static long Offset(HttpResponseMessage response, long length)
    {
        if (!response.Headers.TryGetValues("Range", out var ranges)) return 0;
        var range = ranges.First();
        if (!range.StartsWith("bytes=0-", StringComparison.Ordinal)
            || !long.TryParse(range.Substring(8), out var end) || end < 0 || end >= length)
            throw new ExportException("Google returned an invalid upload offset.", 502);
        return end + 1;
    }
    private static DriveFile Verify(DriveFile file, string folder, long bytes)
    {
        if (file.Size != bytes || !file.Parents.Contains(folder) || string.IsNullOrEmpty(file.Url))
            throw new ExportException("Drive file verification did not match the completed export.", 502);
        return file;
    }
    public async Task<DriveFile> Upload(string token, string folder, Guid jobId, string artifact, string name, string mime,
        string path, string? session, Action<string?> checkpoint, Action verifyConnection, CancellationToken ct)
    {
        verifyConnection();
        var bytes = new FileInfo(path).Length;
        var existing = await Find(token, $"'{Q(folder)}' in parents and appProperties has {{ key='msgapiExportId' and value='{jobId:N}' }}"
            + $" and appProperties has {{ key='msgapiArtifact' and value='{Q(artifact)}' }}", ct);
        if (existing != null) return Verify(await GetFile(token, existing.Id, ct), folder, bytes);
        await using var input = System.IO.File.OpenRead(path);
        var buffer = new byte[8 * 1024 * 1024];
        long offset = 0;
        var queryStatus = true;
        var failures = 0;
        while (failures < 5)
        {
            ct.ThrowIfCancellationRequested(); verifyConnection();
            if (session == null)
            {
                session = await Begin(token, folder, jobId, artifact, name, mime, bytes, ct);
                checkpoint(session); queryStatus = true;
            }
            if (!ValidSession(session)) throw new ExportException("Invalid saved upload session.");
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Put, session);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (queryStatus)
                {
                    request.Content = new ByteArrayContent(Array.Empty<byte>());
                    request.Content.Headers.ContentRange = new ContentRangeHeaderValue(bytes);
                }
                else
                {
                    input.Position = offset;
                    var count = (int)Math.Min(buffer.Length, bytes - offset);
                    if (count == 0) throw new ExportException("The export file ended before upload completion.");
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), ct);
                    request.Content = new ByteArrayContent(buffer, 0, count);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(mime);
                    request.Content.Headers.ContentRange = new ContentRangeHeaderValue(offset, offset + count - 1, bytes);
                }
                using var response = await _http.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.NotFound)
                { session = null; checkpoint(null); failures++; continue; }
                if ((int)response.StatusCode >= 500 || (int)response.StatusCode == 429)
                    throw new HttpRequestException("Upload temporarily unavailable.");
                if ((int)response.StatusCode == 308)
                {
                    var next = Offset(response, bytes);
                    if (!queryStatus && next <= offset) throw new HttpRequestException("Upload made no progress.");
                    if (next > offset) failures = 0;
                    offset = next; queryStatus = false; continue;
                }
                Check(response);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var file = File(json.RootElement);
                return Verify(await GetFile(token, file.Id, ct), folder, bytes);
            }
            catch (Exception error) when (error is HttpRequestException || (error is TaskCanceledException && !ct.IsCancellationRequested))
            {
                failures++; queryStatus = true;
                await Task.Delay(TimeSpan.FromSeconds(failures), ct);
            }
        }
        throw new ExportException("Drive upload was interrupted repeatedly. Retry the export.", 502);
    }
}
