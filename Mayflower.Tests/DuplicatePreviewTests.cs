using System.Net;
using System.Security.Claims;
using System.Text;
using Api.Controllers;
using Api.DriveExports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mayflower.Tests;

public class DuplicatePreviewTests
{
    private const string Csv = "ReportType,GroupId,PersonRowId\r\nsample,match-1,80998\r\nsample,match-1,80999\r\n";

    [Fact]
    public async Task Preview_UsesCurrentOwnedDatabaseRowsAndPreservesGroupMembership()
    {
        using var fixture = new Fixture();
        fixture.Drive.Setup(d => d.ReadCsv("access", "folder", "sample-file", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriveCsv("sample-file", "sample.csv", Encoding.UTF8.GetBytes(Csv)));
        fixture.Source.Setup(s => s.Find(7, It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 80998, 80999 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync(People());
        var preview = await fixture.Service.Preview(fixture.Owner, "version", "sample-file", default);
        Assert.True(preview.ReadOnly);
        Assert.Equal("sample", preview.ReportType);
        Assert.Equal(2, preview.PersonCount);
        var group = Assert.Single(preview.Groups);
        Assert.Equal("match-1", group.GroupId);
        Assert.Equal(1850, group.RepresentativeYear);
        Assert.Equal(new[] { "Tree A", "Tree B" }, group.People.Select(p => p.Origin));
        Assert.Equal(new[] { 80998, 80999 }, group.People.Select(p => p.Id));
        fixture.Source.VerifyAll();
        fixture.Source.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("ReportType,GroupId,PersonId\nsample,m,1\nsample,m,2")]
    [InlineData("ReportType,GroupId,PersonRowId\npartial,m,1\npartial,m,2")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,m,0\nsample,m,2")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,m,1\nsample,m,1")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,m,1")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,,1\nsample,,2")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,m,1,extra\nsample,m,2")]
    [InlineData("ReportType,GroupId,PersonRowId\nsample,\"unclosed,1")]
    public void Csv_RejectsMalformedCompleteOrInvalidMembershipReports(string csv) =>
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Parse(Encoding.UTF8.GetBytes(csv), default));

    [Fact]
    public void Csv_AcceptsUtf8BomQuotedFieldsAndRejectsOversizedOrInvalidUtf8Input()
    {
        var csv = "\uFEFFReportType,GroupId,PersonRowId\n\"sample\",\"match, one\",1\nsample,\"match, one\",2\n";
        Assert.Equal("match, one", DuplicatePreviewCsv.Parse(Encoding.UTF8.GetBytes(csv), default)[0].GroupId);
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Parse(new byte[] { 0xff, 0xff }, default));
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Parse(new byte[DuplicatePreviewCsv.MaxBytes + 1], default));
        var tooMany = "ReportType,GroupId,PersonRowId\n" + string.Join("\n", Enumerable.Range(1, DuplicatePreviewCsv.MaxRows + 1).Select(i => $"sample,m,{i}"));
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Parse(Encoding.UTF8.GetBytes(tooMany), default));
    }

    [Fact]
    public async Task Preview_MissingOrUnownedPersonFailsWithoutReturningOtherPeople()
    {
        using var fixture = new Fixture();
        fixture.Csv(Csv);
        fixture.Source.Setup(s => s.Find(7, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(People().Take(1).ToArray());
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner, "version", "sample-file", default));
        Assert.Contains("not found in your records", error.Message);
    }

    [Fact]
    public async Task Preview_RejectsMultiplePeopleFromOneTreeOrMultipleRepresentativesForOneCombination()
    {
        using var fixture = new Fixture(); fixture.Csv(Csv);
        fixture.Source.Setup(s => s.Find(7, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { People()[0], People()[1] with { Origin = "Tree A" } });
        await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner, "version", "sample-file", default));
        fixture.Csv(Csv + "sample,match-2,80998\nsample,match-2,80999\n");
        fixture.Source.Setup(s => s.Find(7, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(People());
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner, "version", "sample-file", default));
        Assert.Contains("more than one representative", error.Message);
    }

    [Fact]
    public async Task Preview_RejectsOwnerAndConnectionChangesBeforeReadingPeople()
    {
        using var fixture = new Fixture();
        await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner with { UserId = 8 }, "version", "sample-file", default));
        await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner, "old-version", "sample-file", default));
        fixture.Drive.Setup(d => d.ReadCsv("access", "folder", "sample-file", It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            fixture.Store.Disconnect(fixture.Owner.Subject);
            return new DriveCsv("sample-file", "sample.csv", Encoding.UTF8.GetBytes(Csv));
        });
        await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(fixture.Owner, "version", "sample-file", default));
        fixture.Source.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Controller_RequiresMappedVerifiedWebsiteIdentity()
    {
        using var fixture = new Fixture();
        var controller = new DuplicatePreviewController(fixture.Options, fixture.Exports, fixture.Imports)
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var result = Assert.IsType<ObjectResult>(await controller.Preview(new("sample-file", "version"), default));
        Assert.Equal(401, result.StatusCode);
        fixture.Drive.VerifyNoOtherCalls(); fixture.Source.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DriveReader_ReportsPerFileAccessFailureWithoutRequestingFileContent()
    {
        using var handler = new ReaderHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler);
        var gateway = new GoogleDriveGateway(http, new DriveExportOptions());
        var error = await Assert.ThrowsAsync<ExportException>(() => gateway.ReadCsv("access", "folder", "sample-file", default));
        Assert.Equal(403, error.StatusCode);
        Assert.Contains("file picker", error.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("different-folder", 70, "text/csv", "sample.csv")]
    [InlineData("folder", 10485761, "text/csv", "sample.csv")]
    [InlineData("folder", 70, "application/vnd.google-apps.spreadsheet", "sample.csv")]
    [InlineData("folder", 70, "text/plain", "sample.txt")]
    public async Task DriveReader_RejectsWrongFolderOversizedAndNonCsvFiles(string folder, long bytes, string mime, string name)
    {
        using var handler = new ReaderHandler(_ => Json($"{{\"id\":\"sample-file\",\"name\":\"{name}\",\"mimeType\":\"{mime}\",\"size\":\"{bytes}\",\"parents\":[\"{folder}\"]}}"));
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<ExportException>(() => new GoogleDriveGateway(http, new()).ReadCsv("access", "folder", "sample-file", default));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task DriveReader_DownloadsOriginalBytesFromFixedGoogleEndpointAndEnforcesStreamLimit()
    {
        using var handler = new ReaderHandler(request => request.RequestUri!.Query.Contains("alt=media")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Csv) }
            : Json($"{{\"id\":\"sample-file\",\"name\":\"sample.csv\",\"mimeType\":\"text/csv\",\"size\":\"{Encoding.UTF8.GetByteCount(Csv)}\",\"parents\":[\"folder\"]}}"));
        using var http = new HttpClient(handler);
        var gateway = new GoogleDriveGateway(http, new());
        Assert.Equal(Csv, Encoding.UTF8.GetString((await gateway.ReadCsv("access", "folder", "sample-file", default)).Content));
        await Assert.ThrowsAsync<ExportException>(() => gateway.ReadCsv("access", "folder", "https://untrusted.example/file", default));
        Assert.Equal(2, handler.Calls);
        using var oversized = new ReaderHandler(request => request.RequestUri!.Query.Contains("alt=media")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[DuplicatePreviewCsv.MaxBytes + 1]) }
            : Json("{\"id\":\"sample-file\",\"name\":\"sample.csv\",\"mimeType\":\"text/csv\",\"size\":\"70\",\"parents\":[\"folder\"]}"));
        using var bigHttp = new HttpClient(oversized);
        await Assert.ThrowsAsync<ExportException>(() => new GoogleDriveGateway(bigHttp, new()).ReadCsv("access", "folder", "sample-file", default));
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task CreateSample_CreatesOnlyAnAppOwnedHeaderFileAndRemovesPrivateSpool()
    {
        using var fixture = new Fixture();
        var requestId = Guid.NewGuid();
        fixture.Drive.Setup(d => d.Upload("access", "folder", requestId, "duplicate-sample", It.IsAny<string>(), "text/csv", It.IsAny<string>(),
            null, It.IsAny<Action<string?>>(), It.IsAny<Action>(), It.IsAny<CancellationToken>()))
            .Returns<string, string, Guid, string, string, string, string, string?, Action<string?>, Action, CancellationToken>((token, folder, id, artifact, name, mime, path, session, checkpoint, verify, ct) =>
            {
                verify();
                Assert.StartsWith("DuplicateSuggestions_SAMPLE_", name);
                Assert.Equal("ReportType,GroupId,PersonRowId\r\n", File.ReadAllText(path));
                return Task.FromResult(new DriveFile("new-file", "https://drive.google.com/file/d/new-file/view", new FileInfo(path).Length, new[] { folder }));
            });
        var result = await fixture.Exports.CreateDuplicateSample(fixture.Owner, "version", requestId, default);
        Assert.Equal("new-file", result.Id);
        Assert.Empty(Directory.EnumerateFiles(fixture.Options.DataDirectory, "duplicate-template-*"));
        fixture.Source.VerifyNoOtherCalls();
        await Assert.ThrowsAsync<ExportException>(() => fixture.Exports.CreateDuplicateSample(fixture.Owner, "version", Guid.Empty, default));
    }
    private sealed class ReaderHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("www.googleapis.com", request.RequestUri!.Host);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal("access", request.Headers.Authorization.Parameter);
            return Task.FromResult(response(request));
        }
    }
    private static DuplicatePreviewPerson[] People() => new[] {
        new DuplicatePreviewPerson(80998, 10, "Tree A", "Anne", "Example", 1849, 1849, "Lincoln"),
        new DuplicatePreviewPerson(80999, 11, "Tree B", "Anne", "Example", 1850, 1850, "Lincoln") };

    internal sealed class Fixture : IDisposable
    {
        public readonly ExportIdentity Owner = new("website-subject", 7);
        public readonly Mock<IExportDrive> Drive = new(MockBehavior.Strict);
        public readonly Mock<IDuplicatePreviewSource> Source = new(MockBehavior.Strict);
        public readonly Mock<IDuplicateListStore> Lists = new(MockBehavior.Strict);
        public readonly EphemeralDataProtectionProvider Protection = new();
        public DriveExportOptions Options { get; }
        public ExportStore Store { get; }
        public DuplicatePreviewService Service { get; }
        public DriveExportService Exports { get; }
        public DuplicateImportService Imports { get; }
        public Fixture()
        {
            Options = new DriveExportOptions { WebsiteClientId = "website", ClientId = "drive", ClientSecret = "test",
                ExpectedDriveEmail = "genealogy@example.test", RedirectUri = "http://localhost:5001/callback", ReturnUri = "http://localhost:1234/controlpanel",
                DataDirectory = Path.Combine(Path.GetTempPath(), "MSGAPI-DuplicatePreview-" + Guid.NewGuid().ToString("N")),
                Owners = new() { new() { Email = "website@example.test", GoogleSubject = Owner.Subject, UserId = Owner.UserId } } };
            Store = new ExportStore(Options);
            var protection = Protection;
            Store.SaveConnection(new DriveConnection(Owner.Subject, Owner.UserId, "drive", Options.ExpectedDriveEmail,
                protection.CreateProtector("MSGAPI.DriveExports.v1").Protect("refresh"), "folder", "https://drive.google.com/drive/folders/folder", "version"));
            Drive.Setup(d => d.Refresh("refresh", It.IsAny<CancellationToken>())).ReturnsAsync("access");
            Exports = new DriveExportService(Options, Store, Drive.Object, protection);
            Service = new DuplicatePreviewService(Exports, Source.Object);
            Imports = new DuplicateImportService(Service, Lists.Object, Exports, protection);
        }
        public void Csv(string csv) => Drive.Setup(d => d.ReadCsv("access", "folder", "sample-file", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriveCsv("sample-file", "sample.csv", Encoding.UTF8.GetBytes(csv)));
        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var file in Directory.EnumerateFiles(Options.DataDirectory)) File.Delete(file);
            Directory.Delete(Options.DataDirectory);
        }
    }
}
