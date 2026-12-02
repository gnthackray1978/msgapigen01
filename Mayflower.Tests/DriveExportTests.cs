using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Api.Controllers;
using Api.DriveExports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ConfigHelper;
using Microsoft.VisualBasic.FileIO;

namespace Mayflower.Tests;

public class DriveExportTests
{
    [Fact]
    public async Task Registration_ResolvesWorkerAndStaysIdleUntilConfigured()
    {
        var directory = Path.Combine(Path.GetTempPath(), "MSGAPI-DriveRegistration-" + Guid.NewGuid().ToString("N"));
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
                ["DriveExport:DataDirectory"] = directory, ["DriveExport:WebsiteClientId"] = "" });
            builder.Services.AddSingleton<IMSGConfigHelper>(Mock.Of<IMSGConfigHelper>());
            builder.Services.AddDriveExports(builder.Configuration, builder.Environment);
            await using var app = builder.Build();
            var worker = app.Services.GetServices<IHostedService>().OfType<DriveExportWorker>().Single();
            await worker.StartAsync(CancellationToken.None);
            Assert.False(app.Services.GetRequiredService<DriveExportOptions>().Configured);
            Assert.Null(app.Services.GetRequiredService<ExportStore>().Latest("any-owner"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory))
            {
                foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
                Directory.Delete(Path.Combine(directory, "keys"));
                Directory.Delete(directory);
            }
        }
    }

    private static DriveExportOptions Options(string directory) => new()
    {
        WebsiteClientId = "website-client", ClientId = "drive-client", ClientSecret = "test-secret",
        RedirectUri = "http://localhost:5001/exports/drive/connection/callback",
        ReturnUri = "http://localhost:1234/controlpanel", DataDirectory = directory,
        ExpectedDriveEmail = "genealogy@example.test",
        Owners = new() { new() { Email = "website@example.test", GoogleSubject = "website-subject", UserId = 7 } }
    };
    private static ClaimsPrincipal Principal(string email = "website@example.test", string verified = "true", string subject = "website-subject") =>
        new(new ClaimsIdentity(new[] { new Claim("sub", subject), new Claim(ClaimTypes.Email, email),
            new Claim("email_verified", verified) }, "test"));

    [Fact]
    public async Task Csv_PreservesAllRowsEscapingParentIdsAndInvariantCoordinates()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            using var stream = new MemoryStream();
            var count = await PersonSnapshot.WriteAsync(stream, Rows(3), CancellationToken.None);
            Assert.Equal(3, count);
            stream.Position = 0;
            using var parser = new TextFieldParser(stream) { HasFieldsEnclosedInQuotes = true };
            parser.SetDelimiters(",");
            var headers = parser.ReadFields()!;
            Assert.Equal(PersonSnapshot.Columns, headers);
            var first = parser.ReadFields()!;
            Assert.Equal("Anne \"Nancy\",\r\nSmith", first[Array.IndexOf(headers, "FirstName")]);
            Assert.Equal("Smith", first[Array.IndexOf(headers, "Surname")]);
            Assert.Equal("0", first[Array.IndexOf(headers, "YearStart")]);
            Assert.Equal("52.12", first[Array.IndexOf(headers, "Lat")]);
            Assert.Equal("15", first[Array.IndexOf(headers, "FatherId")]);
            Assert.Equal("1", first[Array.IndexOf(headers, "ImportId")]);
            Assert.Equal("Jones", parser.ReadFields()![Array.IndexOf(headers, "Surname")]);
            Assert.NotNull(parser.ReadFields()); Assert.True(parser.EndOfData);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public async Task Csv_StreamsFiftyThousandPeopleWithoutFiltering()
    {
        using var output = new MemoryStream();
        var count = await PersonSnapshot.WriteAsync(output, Rows(50000, () => Assert.True(output.Length > 0)), CancellationToken.None);
        Assert.Equal(50000, count);
        Assert.True(output.Length > 1_000_000);
    }

    private static async IAsyncEnumerable<object?[]> Rows(int count, Action? streamingCheck = null)
    {
        for (var index = 0; index < count; index++)
        {
            if (index == 10000) streamingCheck?.Invoke();
            var row = new object?[PersonSnapshot.Columns.Length];
            void Set(string name, object value) => row[Array.IndexOf(PersonSnapshot.Columns, name)] = value;
            Set("Id", index + 1); Set("UserId", 7); Set("PersonId", index + 1); Set("ImportId", index % 2 + 1);
            Set("FirstName", index == 0 ? "Anne \"Nancy\",\r\nSmith" : "unknown");
            Set("Surname", index % 2 == 0 ? "Smith" : "Jones"); Set("Origin", "pat tree");
            Set("YearStart", 0); Set("FatherId", 15); Set("Lat", 52.12m);
            yield return row;
        }
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("other@example.test", "true")]
    [InlineData("website@example.test", "false")]
    public void OwnerMapping_FailsClosedForUnmappedOrUnverifiedAccounts(string email, string verified)
    {
        Assert.Throws<ExportException>(() => Options("unused").Resolve(Principal(email, verified)));
    }

    [Fact]
    public async Task OAuth_UsesSingleUseBoundStateAndSeparatesWebsiteAndDriveAccounts()
    {
        using var setup = new Fixture();
        var url = setup.Service.Start(new ExportIdentity("website-subject", 7));
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.Equal("offline", query["access_type"]);
        Assert.Contains("drive.file", query["scope"].ToString());
        Assert.Equal("S256", query["code_challenge_method"]);
        await setup.Service.Finish(query["state"].ToString(), "test-code", CancellationToken.None);
        var connection = setup.Store.Connection("website-subject")!;
        Assert.Equal("genealogy@example.test", connection.Email);
        Assert.Equal("drive-subject", connection.DriveSubject);
        Assert.Equal(7, connection.UserId);
        Assert.DoesNotContain("refresh-secret", connection.ProtectedRefreshToken);
        Assert.False(string.IsNullOrEmpty(setup.Drive.Verifier));
        await Assert.ThrowsAsync<ExportException>(() => setup.Service.Finish(query["state"].ToString(), "test-code", CancellationToken.None));
        Assert.Equal(1, setup.Drive.Exchanges);
        await Assert.ThrowsAsync<ExportException>(() => setup.Service.Finish("unrecognised-state", "test-code", CancellationToken.None));
    }

    [Fact]
    public void Store_ExpiresOAuthStateAndKeepsJobsPrivateIdempotentAndDistinct()
    {
        using var setup = new Fixture();
        setup.Store.SaveOAuth("old", "secret", DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.Null(setup.Store.ConsumeOAuth("old"));
        var owner = new ExportIdentity("website-subject", 7);
        var connection = setup.Connection(); setup.Store.SaveConnection(connection);
        var request = Guid.NewGuid();
        var first = setup.Service.Queue(owner, request);
        Assert.Equal(first.Id, setup.Service.Queue(owner, request).Id);
        var second = setup.Service.Queue(owner, Guid.NewGuid());
        Assert.NotEqual(first.FileName, second.FileName);
        Assert.StartsWith("FTMPersonView_", first.FileName);
        Assert.Null(setup.Store.Job("other-owner", first.Id));
        Assert.Null(setup.Store.Latest("other-owner"));
        var storedAgain = new ExportStore(setup.Options);
        Assert.Equal(first.Id, storedAgain.Job(owner.Subject, first.Id)!.Id);
        Assert.DoesNotContain("Protected", JsonSerializer.Serialize(first.PublicView()));
    }

    [Fact]
    public async Task WorkerPipeline_UploadsAllDataAndMetadataAndPreservesEarlierCopies()
    {
        using var setup = new Fixture();
        setup.Store.SaveConnection(setup.Connection());
        var owner = new ExportIdentity("website-subject", 7);
        var first = setup.Service.Queue(owner, Guid.NewGuid());
        var second = setup.Service.Queue(owner, Guid.NewGuid());
        var source = new FakeSource();
        await setup.Service.Run(first, source, CancellationToken.None);
        await setup.Service.Run(second, source, CancellationToken.None);
        Assert.Equal(new[] { 7, 7 }, source.Users);
        Assert.Equal(3, first.Rows); Assert.Equal(3, second.Rows);
        Assert.Equal("completed", setup.Store.Job(owner.Subject, first.Id)!.Status);
        Assert.NotEqual(first.FileUrl, second.FileUrl);
        Assert.Equal(4, setup.Drive.Uploads.Count);
        Assert.All(setup.Drive.Uploads, item => Assert.Equal("folder", item.Folder));
        Assert.All(setup.Drive.Uploads.Where(u => u.Artifact == "metadata"), item =>
        {
            using var metadata = JsonDocument.Parse(item.Text);
            Assert.Equal(3, metadata.RootElement.GetProperty("Rows").GetInt64());
            Assert.True(metadata.RootElement.GetProperty("Bytes").GetInt64() > 0);
            Assert.True(metadata.RootElement.TryGetProperty("fieldGuide", out _));
        });
        Assert.False(File.Exists(setup.Store.CsvPath(first.Id)));
    }

    [Fact]
    public async Task DisconnectedOrChangedConnection_CannotRedirectQueuedExports()
    {
        using var setup = new Fixture(); setup.Store.SaveConnection(setup.Connection());
        var job = setup.Service.Queue(new ExportIdentity("website-subject", 7), Guid.NewGuid());
        setup.Store.SaveConnection(setup.Connection() with { Version = "different-version", Email = "other@example.test" });
        await Assert.ThrowsAsync<ExportException>(() => setup.Service.Run(job, new FakeSource(), CancellationToken.None));
        Assert.Empty(setup.Drive.Uploads);
        Assert.Equal(0, setup.Drive.Refreshes);
    }

    [Fact]
    public void Controller_BindsDestinationAndDoesNotExposeAnotherOwnersJob()
    {
        using var setup = new Fixture(); setup.Store.SaveConnection(setup.Connection());
        var owner = new ExportIdentity("website-subject", 7);
        var job = setup.Service.Queue(owner, Guid.NewGuid());
        var controller = new DriveExportController(setup.Options, setup.Store, setup.Service)
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Principal() } } };
        Assert.IsType<OkObjectResult>(controller.Connection());
        var mismatch = Assert.IsType<ObjectResult>(controller.Export(new DriveExportController.StartExport(Guid.NewGuid(), "stale-connection")));
        Assert.Equal(409, mismatch.StatusCode);
        setup.Options.Owners.Add(new ExportOwner { Email = "second@example.test", UserId = 8 });
        controller.ControllerContext.HttpContext.User = Principal("second@example.test", subject: "second-subject");
        Assert.IsType<NotFoundResult>(controller.Status(job.Id));
        Assert.IsType<NoContentResult>(controller.Disconnect());
        Assert.NotNull(setup.Store.Connection(owner.Subject));
    }

    [Fact]
    public async Task ShutdownRecovery_RetainsSnapshotAndEncryptedUploadSession()
    {
        using var setup = new Fixture(); setup.Store.SaveConnection(setup.Connection());
        var job = setup.Service.Queue(new ExportIdentity("website-subject", 7), Guid.NewGuid());
        using var cancellation = new CancellationTokenSource();
        setup.Drive.Interrupt = cancellation;
        await Assert.ThrowsAsync<OperationCanceledException>(() => setup.Service.Run(job, new FakeSource(), cancellation.Token));
        var saved = setup.Store.Job(job.Owner, job.Id)!;
        Assert.NotNull(saved.ProtectedUploadSession);
        Assert.DoesNotContain("upload_id=secret", saved.ProtectedUploadSession);
        Assert.True(File.Exists(setup.Store.CsvPath(job.Id)));
        setup.Store.Recover(); var resumed = setup.Store.Claim()!;
        setup.Drive.Interrupt = null;
        var source = new Mock<IPersonSnapshotSource>(MockBehavior.Strict);
        await setup.Service.Run(resumed, source.Object, CancellationToken.None);
        source.VerifyNoOtherCalls();
        Assert.Equal("completed", setup.Store.Job(job.Owner, job.Id)!.Status);
        Assert.Contains("upload_id=secret", setup.Drive.ResumedSession!);
    }

    private sealed class Fixture : IDisposable
    {
        public DriveExportOptions Options { get; }
        public ExportStore Store { get; }
        public DriveExportService Service { get; }
        public FakeDrive Drive { get; } = new();
        private readonly EphemeralDataProtectionProvider _protection = new();
        public Fixture()
        {
            Options = DriveExportTests.Options(Path.Combine(Path.GetTempPath(), "MSGAPI-DriveTests-" + Guid.NewGuid().ToString("N")));
            Store = new ExportStore(Options); Service = new DriveExportService(Options, Store, Drive, _protection);
        }
        public DriveConnection Connection() => new("website-subject", 7, "drive-subject", "genealogy@example.test",
            _protection.CreateProtector("MSGAPI.DriveExports.v1").Protect("refresh-secret"), "folder", "https://drive.google.com/drive/folders/folder", "version");
        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            // Only files directly created in this fixture's unique temporary directory.
            foreach (var path in Directory.EnumerateFiles(Options.DataDirectory)) File.Delete(path);
            Directory.Delete(Options.DataDirectory);
        }
    }
    private sealed class FakeSource : IPersonSnapshotSource
    {
        public List<int> Users { get; } = new();
        public IAsyncEnumerable<object?[]> Rows(int userId, CancellationToken cancellationToken) { Users.Add(userId); return DriveExportTests.Rows(3); }
    }
    private sealed class FakeDrive : IExportDrive
    {
        public Task<DriveCsv> ReadCsv(string token, string folder, string fileId, CancellationToken ct) => throw new NotSupportedException();
        public int Exchanges, Refreshes;
        public string? Verifier, ResumedSession;
        public CancellationTokenSource? Interrupt;
        public List<(string Folder, string Artifact, string Text)> Uploads { get; } = new();
        public Task<GoogleTokens> Exchange(string code, string verifier, CancellationToken ct)
        { Exchanges++; Verifier = verifier; return Task.FromResult(new GoogleTokens("access", "refresh-secret")); }
        public Task<string> Refresh(string refreshToken, CancellationToken ct) { Assert.Equal("refresh-secret", refreshToken); Refreshes++; return Task.FromResult("access"); }
        public Task<DriveAccount> Account(string token, CancellationToken ct) => Task.FromResult(new DriveAccount("drive-subject", "genealogy@example.test"));
        public Task<DriveFile> Folder(string token, CancellationToken ct) => Task.FromResult(new DriveFile("folder", "https://drive.google.com/drive/folders/folder", 0, Array.Empty<string>()));
        public Task<DriveFile> Upload(string token, string folder, Guid jobId, string artifact, string name, string mime, string path,
            string? session, Action<string?> checkpoint, Action verifyConnection, CancellationToken ct)
        {
            verifyConnection();
            if (Interrupt != null) { checkpoint("https://www.googleapis.com/upload/drive/v3/files?upload_id=secret"); Interrupt.Cancel(); ct.ThrowIfCancellationRequested(); }
            if (artifact == "people") ResumedSession = session;
            Uploads.Add((folder, artifact, File.ReadAllText(path)));
            return Task.FromResult(new DriveFile(jobId + artifact, "https://drive.google.com/file/d/" + jobId + artifact, new FileInfo(path).Length, new[] { folder }));
        }
    }
}
