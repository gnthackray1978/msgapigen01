using System.Text.Json;
using Api.AncestryLinks;
using Api.DriveExports;
using Microsoft.AspNetCore.DataProtection;

namespace Mayflower.Tests;

public class AncestryLinkServiceTests
{
    private static string Url(int person) => $"https://www.ancestry.co.uk/family-tree/tree/12/family?cfpid={person}";
    private static string Row(string name, int person = 101) =>
        $"<tr class=resultItem><td><a class=underline href=/family-tree/person/tree/12/person/{person}>{name}, </a></td></tr>";
    private static readonly ExportIdentity Owner = new("website-subject", 7);

    [Fact]
    public async Task Preview_ReadsOwnedImportWithoutWritesAndAuthorizesOnlyReadyRows()
    {
        using var fixture = new Fixture();
        fixture.Store.People = new[] {
            new AncestryTree(1, "Ready", null), new AncestryTree(2, "Same", Url(102)),
            new AncestryTree(3, "Conflict", Url(999)), new AncestryTree(4, "Ambiguous", null),
            new AncestryTree(5, "AMBIGUOUS", null), new AncestryTree(6, "Duplicate", null)
        };
        var html = Row("Ready") + Row("Same", 102) + Row("Conflict", 103) + Row("Unknown", 104)
            + Row("Ambiguous", 105) + Row("Duplicate", 106) + Row("_23_Duplicate_mat", 107);
        var preview = await fixture.Service.Preview(Owner, 5, html, default);
        Assert.Equal(new[] { "ready", "unchanged", "conflict", "unmatched", "ambiguous", "duplicate", "duplicate" }, preview.Proposals.Select(row => row.Status));
        Assert.NotNull(preview.PreviewToken);
        Assert.Equal(new[] { (7, 5) }, fixture.Store.Reads);
        Assert.Empty(fixture.Store.Applies);
        var approval = fixture.Decode(preview.PreviewToken!);
        Assert.Equal(Owner.Subject, approval.Subject);
        Assert.Equal(7, approval.UserId);
        Assert.Equal(5, approval.ImportId);
        Assert.Equal(AncestryLinkService.Fingerprint(fixture.Store.People), approval.SnapshotHash);
        Assert.InRange(approval.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));
        var allowed = Assert.Single(approval.Links);
        Assert.Equal(new ReadyAncestryLink(1, "Ready", Url(101)), allowed);
    }

    [Theory]
    [InlineData("same")]
    [InlineData("conflict")]
    [InlineData("unmatched")]
    [InlineData("ambiguous")]
    [InlineData("duplicate")]
    public async Task Preview_ProvidesNoSaveTokenWithoutAnApplicableNewLink(string scenario)
    {
        using var fixture = new Fixture();
        var html = Row("Anna");
        fixture.Store.People = scenario switch {
            "same" => new[] { new AncestryTree(1, "Anna", Url(101)) },
            "conflict" => new[] { new AncestryTree(1, "Anna", Url(999)) },
            "ambiguous" => new[] { new AncestryTree(1, "Anna", null), new AncestryTree(2, "ANNA", null) },
            "unmatched" => new[] { new AncestryTree(1, "Other", null) },
            _ => new[] { new AncestryTree(1, "Anna", null) }
        };
        if (scenario == "duplicate") html += Row("Anna", 102);
        var preview = await fixture.Service.Preview(Owner, 5, html, default);
        Assert.Null(preview.PreviewToken);
        Assert.DoesNotContain(preview.Proposals, row => row.Status == "ready");
        Assert.Empty(fixture.Store.Applies);
    }

    [Fact]
    public async Task Apply_PassesOnlyPreviewedLinksAndScopeToTheStore()
    {
        using var fixture = new Fixture();
        var preview = await fixture.Service.Preview(Owner, 5, Row("Anna"), default);
        var result = await fixture.Service.Apply(Owner, 5, preview.PreviewToken!, default);
        Assert.Equal(new AncestryLinkResult(1, 0), result);
        var save = Assert.Single(fixture.Store.Applies);
        Assert.Equal(7, save.UserId);
        Assert.Equal(5, save.ImportId);
        Assert.Equal(AncestryLinkService.Fingerprint(fixture.Store.People), save.SnapshotHash);
        Assert.Equal(new ReadyAncestryLink(1, "Anna", Url(101)), Assert.Single(save.Links));
    }

    [Theory]
    [InlineData("subject")]
    [InlineData("user")]
    [InlineData("import")]
    [InlineData("expired")]
    [InlineData("empty-links")]
    public async Task Apply_RejectsMismatchedExpiredOrEmptyApprovalsWithoutStoreWrites(string scenario)
    {
        using var fixture = new Fixture();
        var preview = await fixture.Service.Preview(Owner, 5, Row("Anna"), default);
        var owner = scenario == "subject" ? new ExportIdentity("different-subject", 7)
            : scenario == "user" ? new ExportIdentity(Owner.Subject, 8) : Owner;
        var importId = scenario == "import" ? 6 : 5;
        var approval = fixture.Decode(preview.PreviewToken!);
        if (scenario == "expired") approval = approval with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        if (scenario == "empty-links") approval = approval with { Links = Array.Empty<ReadyAncestryLink>() };
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Apply(owner, importId, fixture.Encode(approval), default));
        Assert.Equal(409, error.StatusCode);
        Assert.Empty(fixture.Store.Applies);
    }

    [Fact]
    public async Task Apply_RejectsMissingTamperedAndForeignProtectedTokens()
    {
        using var fixture = new Fixture();
        using var other = new Fixture();
        var preview = await fixture.Service.Preview(Owner, 5, Row("Anna"), default);
        var foreignPreview = await other.Service.Preview(Owner, 5, Row("Anna"), default);
        var tampered = (preview.PreviewToken![0] == 'A' ? "B" : "A") + preview.PreviewToken[1..];
        foreach (var token in new[] { "", "invalid", tampered, foreignPreview.PreviewToken! })
        {
            var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Apply(Owner, 5, token, default));
            Assert.Equal(409, error.StatusCode);
        }
        Assert.Empty(fixture.Store.Applies);
    }

    [Fact]
    public async Task Apply_PropagatesChangedSnapshotConflictFromAtomicStore()
    {
        using var fixture = new Fixture();
        var preview = await fixture.Service.Preview(Owner, 5, Row("Anna"), default);
        fixture.Store.People = new[] { new AncestryTree(1, "Anna renamed", null) };
        var error = await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Apply(Owner, 5, preview.PreviewToken!, default));
        Assert.Equal(409, error.StatusCode);
    }

    [Fact]
    public async Task Preview_RejectsAbsentImportBeforeReadingTheStore()
    {
        using var fixture = new Fixture();
        await Assert.ThrowsAsync<ExportException>(() => fixture.Service.Preview(Owner, 0, Row("Anna"), default));
        Assert.Empty(fixture.Store.Reads);
        Assert.Empty(fixture.Store.Applies);
    }

    [Fact]
    public void Fingerprint_IsOrderIndependentAndDetectsNameOrLinkChanges()
    {
        var first = new AncestryTree(1, "Anna", null);
        var second = new AncestryTree(2, "Other", null);
        Assert.Equal(AncestryLinkService.Fingerprint(new[] { first, second }), AncestryLinkService.Fingerprint(new[] { second, first }));
        Assert.NotEqual(AncestryLinkService.Fingerprint(new[] { first }), AncestryLinkService.Fingerprint(new[] { first with { Name = "Renamed" } }));
        Assert.NotEqual(AncestryLinkService.Fingerprint(new[] { first }), AncestryLinkService.Fingerprint(new[] { first with { AncestryLink = Url(101) } }));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly EphemeralDataProtectionProvider _provider = new();
        public readonly Store Store = new();
        public AncestryLinkService Service { get; }
        public Fixture() => Service = new AncestryLinkService(Store, _provider);
        public AncestryLinkApproval Decode(string token) => JsonSerializer.Deserialize<AncestryLinkApproval>(
            _provider.CreateProtector("MSGAPI.AncestryLinks.Preview.v1").Unprotect(token))!;
        public string Encode(AncestryLinkApproval approval) => _provider.CreateProtector("MSGAPI.AncestryLinks.Preview.v1").Protect(JsonSerializer.Serialize(approval));
        public void Dispose() { }
    }

    private sealed class Store : IAncestryLinkStore
    {
        public IReadOnlyList<AncestryTree> People = new[] { new AncestryTree(1, "Anna", null) };
        public readonly List<(int UserId, int ImportId)> Reads = new();
        public readonly List<(int UserId, int ImportId, string SnapshotHash, IReadOnlyList<ReadyAncestryLink> Links)> Applies = new();
        public Task<IReadOnlyList<AncestryImport>> Imports(int userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<OwnedAncestryLink>> Links(int userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AncestryTree>> Trees(int userId, int importId, CancellationToken ct)
        { Reads.Add((userId, importId)); return Task.FromResult(People); }
        public Task<AncestryLinkResult> Apply(int userId, int importId, string snapshotHash, IReadOnlyList<ReadyAncestryLink> links, CancellationToken ct)
        {
            Applies.Add((userId, importId, snapshotHash, links));
            if (AncestryLinkService.Fingerprint(People) != snapshotHash) throw new ExportException("Preview again.", 409);
            return Task.FromResult(new AncestryLinkResult(links.Count, 0));
        }
    }
}
