using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Api.DriveExports;

namespace Mayflower.Tests;

public class DriveUploadTests
{
    [Theory]
    [InlineData("https://attacker.example/upload/drive/v3/files")]
    [InlineData("http://www.googleapis.com/upload/drive/v3/files")]
    [InlineData("https://www.googleapis.com/unexpected/path")]
    public void UploadSession_MustTargetTheGoogleUploadEndpoint(string uri) => Assert.False(GoogleDriveGateway.ValidSession(uri));

    [Fact]
    public async Task Upload_ResumesFromServerOffsetAfterInterruptedChunkAndVerifiesCompletedFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "MSGAPI-upload-" + Guid.NewGuid().ToString("N"));
        const int chunk = 8 * 1024 * 1024;
        using (var file = File.Create(path)) file.SetLength(chunk + 1);
        var checks = 0;
        string? savedSession = null;
        var handler = new ScriptHandler(async (request, step) =>
        {
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal("access", request.Headers.Authorization.Parameter);
            switch (step)
            {
                case 0:
                    Assert.Contains("q=", request.RequestUri!.Query);
                    return Json("{\"files\":[]}");
                case 1:
                    Assert.Equal(HttpMethod.Post, request.Method);
                    Assert.Contains("uploadType=resumable", request.RequestUri!.Query);
                    using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync()))
                        Assert.Equal("folder", body.RootElement.GetProperty("parents")[0].GetString());
                    var started = new HttpResponseMessage(HttpStatusCode.OK);
                    started.Headers.Location = new Uri("https://www.googleapis.com/upload/drive/v3/files?upload_id=test");
                    return started;
                case 2:
                    Assert.Equal($"bytes */{chunk + 1}", request.Content!.Headers.ContentRange!.ToString());
                    return new HttpResponseMessage((HttpStatusCode)308);
                case 3:
                    Assert.Equal($"bytes 0-{chunk - 1}/{chunk + 1}", request.Content!.Headers.ContentRange!.ToString());
                    Assert.Equal(chunk, (await request.Content.ReadAsByteArrayAsync()).Length);
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                case 4:
                    Assert.Equal($"bytes */{chunk + 1}", request.Content!.Headers.ContentRange!.ToString());
                    var resumed = new HttpResponseMessage((HttpStatusCode)308);
                    resumed.Headers.TryAddWithoutValidation("Range", $"bytes=0-{chunk - 1}");
                    return resumed;
                case 5:
                    Assert.Equal($"bytes {chunk}-{chunk}/{chunk + 1}", request.Content!.Headers.ContentRange!.ToString());
                    Assert.Single(await request.Content.ReadAsByteArrayAsync());
                    return Json("{\"id\":\"file\"}");
                case 6:
                    Assert.Contains("/files/file", request.RequestUri!.AbsolutePath);
                    return Json($"{{\"id\":\"file\",\"size\":\"{chunk + 1}\",\"parents\":[\"folder\"],\"webViewLink\":\"https://drive.google.com/file/d/file\"}}");
                default: throw new Xunit.Sdk.XunitException("Unexpected HTTP call.");
            }
        });
        try
        {
            using var http = new HttpClient(handler);
            var gateway = new GoogleDriveGateway(http, new DriveExportOptions());
            var result = await gateway.Upload("access", "folder", Guid.NewGuid(), "people", "snapshot.csv", "text/csv", path,
                null, value => savedSession = value, () => checks++, CancellationToken.None);
            Assert.Equal(chunk + 1, result.Size);
            Assert.Equal(7, handler.Calls);
            Assert.NotNull(savedSession); Assert.True(checks >= 4);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Upload_ReconcilesAlreadyCompletedJobWithoutCreatingAnotherFile()
    {
        var path = Path.GetTempFileName(); await File.WriteAllTextAsync(path, "csv");
        var file = "{\"id\":\"file\",\"size\":\"3\",\"parents\":[\"folder\"],\"webViewLink\":\"https://drive.google.com/file/d/file\"}";
        var handler = new ScriptHandler((request, step) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Task.FromResult(Json(step == 0 ? "{\"files\":[" + file + "]}" : file));
        });
        try
        {
            using var http = new HttpClient(handler);
            await new GoogleDriveGateway(http, new DriveExportOptions()).Upload("access", "folder", Guid.NewGuid(), "people", "snapshot.csv", "text/csv", path,
                null, _ => throw new Xunit.Sdk.XunitException("No upload should start."), () => { }, CancellationToken.None);
            Assert.Equal(2, handler.Calls);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task DestinationAccount_MustMatchTheConfiguredGenealogyEmail()
    {
        var handler = new ScriptHandler((_, _) => Task.FromResult(Json("{\"sub\":\"personal\",\"email\":\"personal@example.test\",\"email_verified\":true}")));
        using var http = new HttpClient(handler);
        var gateway = new GoogleDriveGateway(http, new DriveExportOptions { ExpectedDriveEmail = "genealogy@example.test" });
        await Assert.ThrowsAsync<ExportException>(() => gateway.Account("access", CancellationToken.None));
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed class ScriptHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _script;
        public int Calls { get; private set; }
        public ScriptHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> script) => _script = script;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => _script(request, Calls++);
    }
}
