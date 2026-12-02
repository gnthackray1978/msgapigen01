#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ConfigHelper;
using GoogleMapsHelpers;
using QuickGed.Types;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;

namespace Api.DriveExports;

public record DuplicateListState(string Hash, int Entries);
public record DuplicateImportResult(int PreviousEntries, int ImportedEntries, int Groups, bool AlreadyApplied);
public record DuplicateImportApproval(string Subject, int UserId, string ConnectionId, string FileId,
    string ContentHash, string PeopleHash, string ListHash, DateTimeOffset ExpiresAt);
public record DuplicateStoredRow(int? PersonId, string? Ident, string? Origin, int YearStart, int YearEnd,
    string? Location, string? FirstName, string? Surname, int? ImportId, int? MatchType);

public static class DuplicateFingerprints
{
    public static string Text(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public static string People(IEnumerable<DuplicatePreviewPerson> people) => Text(JsonSerializer.Serialize(
        people.DistinctBy(p => p.Id).OrderBy(p => p.Id).ToArray()));
    public static string List(IEnumerable<DuplicateStoredRow> rows) => Text(JsonSerializer.Serialize(
        rows.Select(r => JsonSerializer.Serialize(r)).OrderBy(s => s, StringComparer.Ordinal).ToArray()));
    public static IReadOnlyList<DuplicateStoredRow> Rows(int userId, IReadOnlyList<DuplicatePreviewGroup> groups)
    {
        var rows = new List<DuplicateStoredRow>();
        foreach (var group in groups)
        {
            // Stable across reports, namespaced by owner; CSV group labels are not trusted as database keys.
            var trees = group.People.Select(p => p.Origin).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            var ident = $"drive:{userId}:" + Text(JsonSerializer.Serialize(trees));
            var matchType = trees.Any(t => t.Contains("|pat", StringComparison.OrdinalIgnoreCase)) ? 1
                : trees.Any(t => t.Contains("|mat", StringComparison.OrdinalIgnoreCase)) ? 2 : 0;
            rows.AddRange(group.People.Select(p => new DuplicateStoredRow(p.Id, ident, p.Origin, p.YearStart, p.YearEnd,
                Location.FormatPlace(p.Location), p.FirstName, p.Surname, p.ImportId, matchType)));
        }
        return rows;
    }
}

public interface IDuplicateListStore
{
    Task<DuplicateListState> State(int userId, CancellationToken ct);
    Task<DuplicateImportResult> Replace(int userId, IReadOnlyList<DuplicateCsvRow> members, string expectedPeopleHash,
        string expectedListHash, Action verifyConnection, CancellationToken ct);
}

public sealed class SqlDuplicateListStore : IDuplicateListStore
{
    private readonly IMSGConfigHelper _config;
    public SqlDuplicateListStore(IMSGConfigHelper config) => _config = config;
    public async Task<DuplicateListState> State(int userId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        await using var connection = new SqlConnection(_config.MSGGenDB01); await connection.OpenAsync(ct);
        var rows = await Read(connection, null, userId, ct);
        return new DuplicateListState(DuplicateFingerprints.List(rows), rows.Count);
    }
    private static async Task<IReadOnlyList<DuplicateStoredRow>> Read(SqlConnection connection, SqlTransaction? transaction, int userId, CancellationToken ct)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandTimeout = 60;
        command.CommandText = "SELECT [PersonID],[Ident],[Origin],[YearStart],[YearEnd],[Location],[FirstName],[Surname],[ImportId],[MatchType] "
            + "FROM [DNA].[DupeEntries] WHERE [UserId]=@userId;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        var rows = new List<DuplicateStoredRow>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
        int? Number(int i) => reader.IsDBNull(i) ? null : reader.GetInt32(i);
        while (await reader.ReadAsync(ct)) rows.Add(new DuplicateStoredRow(Number(0), Text(1), Text(2), Number(3) ?? 0, Number(4) ?? 0,
            Text(5), Text(6), Text(7), Number(8), Number(9)));
        return rows;
    }
    public async Task<DuplicateImportResult> Replace(int userId, IReadOnlyList<DuplicateCsvRow> members, string expectedPeopleHash,
        string expectedListHash, Action verifyConnection, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        if (members.Count > DuplicatePreviewCsv.MaxRows) throw new ExportException("Too many duplicate entries.");
        await using var connection = new SqlConnection(_config.MSGGenDB01); await connection.OpenAsync(ct);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        // IDs are manually assigned in this existing schema. Lock before allocating them; other users' rows are retained.
        using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandTimeout = 60;
        command.CommandText = "SELECT ISNULL(MAX([ID]),0) FROM [DNA].[DupeEntries] WITH (TABLOCKX,HOLDLOCK);";
        var maximumId = Math.Max(0, Convert.ToInt32(await command.ExecuteScalarAsync(ct)));
        var people = await SqlDuplicatePreviewSource.Read(connection, transaction, userId,
            members.Select(m => m.PersonRowId).Distinct().ToArray(), ct);
        if (DuplicateFingerprints.People(people) != expectedPeopleHash)
            throw new ExportException("The person records changed after preview. Preview the CSV again.", 409);
        var groups = DuplicatePreviewService.Groups(members, people.ToDictionary(p => p.Id));
        var replacement = DuplicateFingerprints.Rows(userId, groups);
        var current = await Read(connection, transaction, userId, ct);
        var currentHash = DuplicateFingerprints.List(current);
        verifyConnection();
        if (currentHash == DuplicateFingerprints.List(replacement))
        {
            await transaction.CommitAsync(ct);
            return new DuplicateImportResult(current.Count, current.Count, groups.Count, true);
        }
        if (currentHash != expectedListHash)
            throw new ExportException("Your duplicate list changed after preview. Preview the CSV again.", 409);
        if (maximumId > int.MaxValue - replacement.Count) throw new ExportException("Duplicate entry identifiers are exhausted.", 409);
        command.CommandText = "DELETE FROM [DNA].[DupeEntries] WHERE [UserId]=@userId;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        await command.ExecuteNonQueryAsync(ct);
        if (replacement.Count > 0)
        {
            using var data = new DataTable();
            foreach (var column in new[] { "ID", "PersonID", "Ident", "Origin", "YearStart", "YearEnd", "Location", "FirstName", "Surname", "ImportId", "UserId", "MatchType" })
                data.Columns.Add(column, column is "ID" or "PersonID" or "YearStart" or "YearEnd" or "ImportId" or "UserId" or "MatchType" ? typeof(int) : typeof(string));
            foreach (var row in replacement) data.Rows.Add(++maximumId, row.PersonId, row.Ident, row.Origin, row.YearStart, row.YearEnd,
                row.Location, row.FirstName, row.Surname, row.ImportId, userId, row.MatchType);
            // Match the actual column spelling as existing databases use both Id and ID conventions.
            command.CommandText = "SELECT TOP (0) * FROM [DNA].[DupeEntries];";
            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using (var schema = await command.ExecuteReaderAsync(ct))
                for (var i = 0; i < schema.FieldCount; i++) columns[schema.GetName(i)] = schema.GetName(i);
            using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.FireTriggers, transaction)
                { DestinationTableName = "[DNA].[DupeEntries]", BulkCopyTimeout = 120 };
            foreach (DataColumn column in data.Columns) bulk.ColumnMappings.Add(column.ColumnName, columns[column.ColumnName]);
            await bulk.WriteToServerAsync(data, ct);
        }
        var stored = await Read(connection, transaction, userId, ct);
        if (DuplicateFingerprints.List(stored) != DuplicateFingerprints.List(replacement))
            throw new ExportException("The database could not retain the validated duplicate entries exactly. The previous list has been preserved.", 409);
        verifyConnection(); ct.ThrowIfCancellationRequested();
        await transaction.CommitAsync(ct);
        return new DuplicateImportResult(current.Count, replacement.Count, groups.Count, false);
    }
}

public sealed class DuplicateImportService
{
    public const string ProtectionPurpose = "MSGAPI.DuplicateImports.Preview.v1";
    private readonly DuplicatePreviewService _preview;
    private readonly IDuplicateListStore _store;
    private readonly DriveExportService _exports;
    private readonly IDataProtector _protector;
    public DuplicateImportService(DuplicatePreviewService preview, IDuplicateListStore store, DriveExportService exports, IDataProtectionProvider protection)
    { _preview = preview; _store = store; _exports = exports; _protector = protection.CreateProtector(ProtectionPurpose); }
    public async Task<DuplicatePreviewResult> Preview(ExportIdentity owner, string connectionId, string fileId, CancellationToken ct)
    {
        var preview = await _preview.Preview(owner, connectionId, fileId, ct);
        if (preview.ReportType != "complete") return preview;
        var state = await _store.State(owner.UserId, ct);
        var approval = new DuplicateImportApproval(owner.Subject, owner.UserId, connectionId, fileId, preview.ContentHash,
            DuplicateFingerprints.People(preview.Groups.SelectMany(g => g.People)), state.Hash, DateTimeOffset.UtcNow.AddMinutes(15));
        return preview with { ExistingEntries = state.Entries, ImportToken = _protector.Protect(JsonSerializer.Serialize(approval)) };
    }
    public async Task<DuplicateImportResult> Import(ExportIdentity owner, string connectionId, string fileId, string previewToken, CancellationToken ct)
    {
        DuplicateImportApproval approval;
        try
        {
            if (string.IsNullOrEmpty(previewToken) || previewToken.Length > 16000) throw new CryptographicException();
            approval = JsonSerializer.Deserialize<DuplicateImportApproval>(_protector.Unprotect(previewToken)) ?? throw new CryptographicException();
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException)
        { throw new ExportException("Preview the complete CSV before replacing your duplicate list.", 409); }
        if (approval.Subject != owner.Subject || approval.UserId != owner.UserId || approval.ConnectionId != connectionId
            || approval.FileId != fileId || approval.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new ExportException("This preview expired or belongs to another file or connection. Preview the CSV again.", 409);
        var preview = await _preview.Preview(owner, connectionId, fileId, ct);
        if (preview.ReportType != "complete") throw new ExportException("Sample reports cannot replace your duplicate list.");
        var peopleHash = DuplicateFingerprints.People(preview.Groups.SelectMany(g => g.People));
        if (preview.ContentHash != approval.ContentHash || peopleHash != approval.PeopleHash)
            throw new ExportException("The CSV or person records changed after preview. Preview the CSV again.", 409);
        var members = preview.Groups.SelectMany(g => g.People.Select(p => new DuplicateCsvRow(g.GroupId, p.Id))).ToArray();
        return await _store.Replace(owner.UserId, members, approval.PeopleHash, approval.ListHash,
            () => _exports.VerifyDuplicateConnection(owner, connectionId), ct);
    }
}
