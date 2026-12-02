using System.Text;
using System.Text.Json;
using Api.DriveExports;
using Microsoft.AspNetCore.DataProtection;

namespace Mayflower.Tests;

public class DuplicateImportTests
{
    private const string Complete = "ReportType,GroupId,PersonRowId\ncomplete,m,80998\ncomplete,m,80999\n";
    private static DuplicatePreviewPerson[] People() => new[] {
        new DuplicatePreviewPerson(80998, 10, "Tree A", "Anne", "Example", 1850, 1850, "Lincoln/England"),
        new DuplicatePreviewPerson(80999, 11, "Tree B", "Anne", "Example", 1850, 1850, "Lincoln/England") };
    private static void Setup(DuplicatePreviewTests.Fixture fixture, string csv = Complete)
    {
        fixture.Csv(csv);
        fixture.Source.Setup(s => s.Find(7, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(People());
        fixture.Lists.Setup(s => s.State(7, It.IsAny<CancellationToken>())).ReturnsAsync(new DuplicateListState("before", 12));
    }

    [Fact]
    public void Csv_DistinguishesCompleteFromSampleAndRequiresAnExplicitEmptyReport()
    {
        Assert.Equal("complete", DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes(Complete), default).ReportType);
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes("ReportType,GroupId,PersonRowId\n"), default));
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes(Complete.Replace("complete,m,80999", "sample,m,80999")), default));
        var empty = DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes("ReportType,GroupId,PersonRowId\ncomplete,__NO_MATCHES__,\n"), default);
        Assert.Equal("complete", empty.ReportType); Assert.Empty(empty.Rows);
        Assert.Throws<ExportException>(() => DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes("ReportType,GroupId,PersonRowId\ncomplete,__NO_MATCHES__,\ncomplete,m,1"), default));
        var larger = "ReportType,GroupId,PersonRowId\n" + string.Join("\n", Enumerable.Range(1, 3000).Select(i => $"complete,m,{i}"));
        Assert.Equal(3000, DuplicatePreviewCsv.Read(Encoding.UTF8.GetBytes(larger), default).Rows.Count);
    }

    [Fact]
    public async Task SamplePreview_DoesNotIssueImportAuthorityOrReadTheExistingDuplicateList()
    {
        using var fixture = new DuplicatePreviewTests.Fixture(); Setup(fixture, Complete.Replace("complete", "sample"));
        var result = await fixture.Imports.Preview(fixture.Owner, "version", "sample-file", default);
        Assert.Null(result.ImportToken); Assert.Null(result.ExistingEntries);
        fixture.Lists.VerifyNoOtherCalls();
        await Assert.ThrowsAsync<ExportException>(() => fixture.Imports.Import(fixture.Owner, "version", "sample-file", "invalid", default));
        fixture.Lists.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CompletePreview_BindsImportToFilePeopleOwnerConnectionAndExistingList()
    {
        using var fixture = new DuplicatePreviewTests.Fixture(); Setup(fixture);
        var preview = await fixture.Imports.Preview(fixture.Owner, "version", "sample-file", default);
        Assert.Equal(12, preview.ExistingEntries); Assert.NotNull(preview.ImportToken);
        fixture.Lists.Setup(s => s.Replace(7, It.Is<IReadOnlyList<DuplicateCsvRow>>(r => r.Count == 2 && r[0].PersonRowId == 80998),
            DuplicateFingerprints.People(People()), "before", It.IsAny<Action>(), It.IsAny<CancellationToken>()))
            .Returns<int, IReadOnlyList<DuplicateCsvRow>, string, string, Action, CancellationToken>((user, rows, peopleHash, listHash, verify, ct) =>
            { verify(); return Task.FromResult(new DuplicateImportResult(12, 2, 1, false)); });
        var result = await fixture.Imports.Import(fixture.Owner, "version", "sample-file", preview.ImportToken!, default);
        Assert.Equal(2, result.ImportedEntries); Assert.Equal(12, result.PreviousEntries);
        fixture.Lists.VerifyAll();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Import_RejectsAChangedFileOrChangedCurrentPersonData(bool changeFile)
    {
        using var fixture = new DuplicatePreviewTests.Fixture(); Setup(fixture);
        var preview = await fixture.Imports.Preview(fixture.Owner, "version", "sample-file", default);
        if (changeFile) fixture.Csv(Complete + "\n");
        else fixture.Source.Setup(s => s.Find(7, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { People()[0] with { YearStart = 1851 }, People()[1] });
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Imports.Import(fixture.Owner, "version", "sample-file", preview.ImportToken!, default));
        Assert.Equal(409, error.StatusCode);
        fixture.Lists.Verify(s => s.Replace(It.IsAny<int>(), It.IsAny<IReadOnlyList<DuplicateCsvRow>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("owner")]
    [InlineData("file")]
    [InlineData("connection")]
    [InlineData("tampered")]
    public async Task Import_RejectsExpiredReplayedAndTamperedPreviewTokensBeforeAnyDriveRead(string kind)
    {
        using var fixture = new DuplicatePreviewTests.Fixture();
        var approval = new DuplicateImportApproval(kind == "owner" ? "other-subject" : fixture.Owner.Subject, fixture.Owner.UserId,
            kind == "connection" ? "old" : "version", kind == "file" ? "other-file" : "sample-file", "file", "people", "list",
            kind == "expired" ? DateTimeOffset.UtcNow.AddMinutes(-1) : DateTimeOffset.UtcNow.AddMinutes(1));
        var token = fixture.Protection.CreateProtector(DuplicateImportService.ProtectionPurpose).Protect(JsonSerializer.Serialize(approval));
        if (kind == "tampered") token = "!!!not-a-token!!!";
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Imports.Import(fixture.Owner, "version", "sample-file", token, default));
        Assert.Equal(409, error.StatusCode);
        fixture.Drive.VerifyNoOtherCalls(); fixture.Source.VerifyNoOtherCalls(); fixture.Lists.VerifyNoOtherCalls();
    }

    [Fact]
    public void StoredGroups_HaveOwnerNamespacedStableKeysAndKeepMaternalPaternalClassification()
    {
        var people = new[] { People()[0] with { Origin = "Tree A|pat" }, People()[1] };
        var group = new DuplicatePreviewGroup("arbitrary-csv-label", 1850, people);
        var first = DuplicateFingerprints.Rows(7, new[] { group });
        var reordered = DuplicateFingerprints.Rows(7, new[] { group with { GroupId = "different-label", People = people.Reverse().ToArray() } });
        Assert.Equal(first[0].Ident, reordered[0].Ident);
        Assert.NotEqual(first[0].Ident, DuplicateFingerprints.Rows(8, new[] { group })[0].Ident);
        Assert.All(first, row => Assert.Equal(1, row.MatchType));
        Assert.Equal(80998, first[0].PersonId);
        Assert.All(DuplicateFingerprints.Rows(7, new[] { group with { People = new[] { People()[0] with { Origin = "Tree A|mat" }, People()[1] } } }),
            row => Assert.Equal(2, row.MatchType));
    }
}
