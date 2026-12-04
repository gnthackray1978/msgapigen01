#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Api.DriveExports;
using Microsoft.AspNetCore.DataProtection;

namespace Api.AncestryLinks;

public record AncestryImport(int Id, string FileName, int TreeCount);
public record OwnedAncestryLink(int TreeId, string Url);
public record ReadyAncestryLink(int TreeId, string TreeName, string Url);
public record AncestryLinkResult(int Updated, int Unchanged);
public record AncestryLinkPreview(IReadOnlyList<AncestryLinkProposal> Proposals, string? PreviewToken);
public record AncestryLinkApproval(string Subject, int UserId, int ImportId, string SnapshotHash,
    DateTimeOffset ExpiresAt, ReadyAncestryLink[] Links);

public interface IAncestryLinkStore
{
    Task<IReadOnlyList<AncestryImport>> Imports(int userId, CancellationToken ct);
    Task<IReadOnlyList<OwnedAncestryLink>> Links(int userId, CancellationToken ct);
    Task<IReadOnlyList<AncestryTree>> Trees(int userId, int importId, CancellationToken ct);
    Task<AncestryLinkResult> Apply(int userId, int importId, string snapshotHash, IReadOnlyList<ReadyAncestryLink> links, CancellationToken ct);
}

public sealed class AncestryLinkService(IAncestryLinkStore store, IDataProtectionProvider protection)
{
    private readonly IDataProtector _protector = protection.CreateProtector("MSGAPI.AncestryLinks.Preview.v1");
    public static string Fingerprint(IEnumerable<AncestryTree> trees) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(trees.OrderBy(tree => tree.Id).ToArray()))));

    public async Task<AncestryLinkPreview> Preview(ExportIdentity owner, int importId, string html, CancellationToken ct)
    {
        if (importId <= 0) throw new ExportException("Choose an imported file.");
        var trees = await store.Trees(owner.UserId, importId, ct);
        var proposals = AncestryLinkParser.Preview(html, trees);
        var ready = proposals.Where(row => row.Status == "ready").Select(row =>
            new ReadyAncestryLink(row.TreeId!.Value, row.TreeName!, row.Url)).ToArray();
        var approval = new AncestryLinkApproval(owner.Subject, owner.UserId, importId, Fingerprint(trees), DateTimeOffset.UtcNow.AddMinutes(15), ready);
        var token = ready.Length == 0 ? null : _protector.Protect(JsonSerializer.Serialize(approval));
        if (token?.Length > 2 * 1024 * 1024) throw new ExportException("Too many links in one preview. Paste fewer search results at a time.");
        return new AncestryLinkPreview(proposals, token);
    }

    public async Task<AncestryLinkResult> Apply(ExportIdentity owner, int importId, string token, CancellationToken ct)
    {
        AncestryLinkApproval approval;
        try
        {
            if (string.IsNullOrEmpty(token) || token.Length > 2 * 1024 * 1024) throw new CryptographicException();
            approval = JsonSerializer.Deserialize<AncestryLinkApproval>(_protector.Unprotect(token)) ?? throw new CryptographicException();
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException)
        { throw new ExportException("Preview the Ancestry links before saving them.", 409); }
        if (approval.Subject != owner.Subject || approval.UserId != owner.UserId || approval.ImportId != importId
            || approval.ExpiresAt <= DateTimeOffset.UtcNow || approval.Links is null || approval.Links.Length == 0)
            throw new ExportException("This preview expired or belongs to a different account or import. Preview again.", 409);
        return await store.Apply(owner.UserId, importId, approval.SnapshotHash, approval.Links, ct);
    }
}
