#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ConfigHelper;
using Microsoft.Data.SqlClient;
using Microsoft.VisualBasic.FileIO;

namespace Api.DriveExports;

public record DuplicateCsvRow(string GroupId, int PersonRowId);
public record DuplicateCsvReport(string ReportType, IReadOnlyList<DuplicateCsvRow> Rows);
public record DuplicatePreviewPerson(int Id, int ImportId, string Origin, string FirstName, string Surname,
    int YearStart, int YearEnd, string Location);
public record DuplicatePreviewGroup(string GroupId, int RepresentativeYear, IReadOnlyList<DuplicatePreviewPerson> People);
public record DuplicatePreviewResult(string FileId, string FileName, string ReportType, bool ReadOnly,
    int PersonCount, IReadOnlyList<DuplicatePreviewGroup> Groups)
{
    public string ContentHash { get; init; } = "";
    public string? ImportToken { get; init; }
    public int? ExistingEntries { get; init; }
}

public static class DuplicatePreviewCsv
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int MaxRows = 50000;
    public const int SampleMaxRows = 2000;

    public static IReadOnlyList<DuplicateCsvRow> Parse(byte[] bytes, CancellationToken ct) => Read(bytes, ct).Rows;
    public static DuplicateCsvReport Read(byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new ExportException("The CSV must contain data and be no larger than 10 MB.");
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            using var parser = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
            parser.SetDelimiters(",");
            var header = parser.ReadFields();
            if (header == null || !header.SequenceEqual(new[] { "ReportType", "GroupId", "PersonRowId" }))
                throw new ExportException("CSV columns must be ReportType,GroupId,PersonRowId, in that order.");
            var rows = new List<DuplicateCsvRow>();
            var memberships = new HashSet<(string, int)>();
            string? reportType = null;
            var emptyReport = false;
            while (!parser.EndOfData)
            {
                ct.ThrowIfCancellationRequested();
                if (rows.Count >= MaxRows) throw new ExportException("A report supports at most 50,000 person rows.");
                var fields = parser.ReadFields();
                if (fields == null || fields.Length != 3) throw new ExportException("Each CSV row must have exactly three fields.");
                var type = fields[0].ToLowerInvariant();
                if (type != "sample" && type != "complete") throw new ExportException("ReportType must be sample or complete.");
                if (reportType != null && reportType != type) throw new ExportException("Use the same ReportType on every row.");
                reportType = type;
                if (type == "sample" && rows.Count >= SampleMaxRows) throw new ExportException("A sample preview supports at most 2,000 person rows.");
                if (type == "complete" && fields[1] == "__NO_MATCHES__" && fields[2] == "" && rows.Count == 0 && !emptyReport)
                { emptyReport = true; continue; }
                if (emptyReport) throw new ExportException("An explicit no-matches report must contain only its single marker row.");
                if (string.IsNullOrWhiteSpace(fields[1]) || fields[1].Length > 100 || fields[1].Any(char.IsControl))
                    throw new ExportException("Each row needs a GroupId of at most 100 characters without line breaks.");
                if (!int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                    throw new ExportException("PersonRowId must be a positive FTMPersonView.Id value.");
                if (!memberships.Add((fields[1], id))) throw new ExportException("A person is listed twice in the same group.");
                rows.Add(new DuplicateCsvRow(fields[1], id));
            }
            if (rows.Count == 0 && !emptyReport) throw new ExportException("The CSV has no person rows. An empty file cannot replace your list.");
            if (rows.GroupBy(r => r.GroupId).Any(g => g.Count() < 2))
                throw new ExportException("Each match group needs at least two people from different trees.");
            return new DuplicateCsvReport(reportType!, rows);
        }
        catch (DecoderFallbackException) { throw new ExportException("Save the CSV as UTF-8 text."); }
        catch (MalformedLineException) { throw new ExportException("The CSV contains an incomplete or incorrectly quoted row."); }
    }
}

public interface IDuplicatePreviewSource
{
    Task<IReadOnlyList<DuplicatePreviewPerson>> Find(int userId, IReadOnlyCollection<int> ids, CancellationToken ct);
}

// Read-only source: the preview never accesses or changes DupeEntries.
public sealed class SqlDuplicatePreviewSource : IDuplicatePreviewSource
{
    private readonly IMSGConfigHelper _config;
    public SqlDuplicatePreviewSource(IMSGConfigHelper config) => _config = config;
    public async Task<IReadOnlyList<DuplicatePreviewPerson>> Find(int userId, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        if (ids.Count > DuplicatePreviewCsv.MaxRows) throw new ExportException("Invalid report person count.");
        if (ids.Count == 0) return Array.Empty<DuplicatePreviewPerson>();
        await using var connection = new SqlConnection(_config.MSGGenDB01);
        await connection.OpenAsync(ct);
        return await Read(connection, null, userId, ids, ct);
    }
    internal static async Task<IReadOnlyList<DuplicatePreviewPerson>> Read(SqlConnection connection, SqlTransaction? transaction,
        int userId, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return Array.Empty<DuplicatePreviewPerson>();
        using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandTimeout = 60;
        command.CommandText = "CREATE TABLE #DuplicatePersonIds ([Id] int PRIMARY KEY);";
        await command.ExecuteNonQueryAsync(ct);
        using var input = new DataTable(); input.Columns.Add("Id", typeof(int));
        foreach (var id in ids.Distinct()) input.Rows.Add(id);
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "#DuplicatePersonIds", BulkCopyTimeout = 60 })
        { bulk.ColumnMappings.Add("Id", "Id"); await bulk.WriteToServerAsync(input, ct); }
        command.CommandText = "SELECT [Id],[ImportId],[Origin],[FirstName],[Surname],[YearStart],[YearEnd],[Location] "
            + "FROM [DNA].[FTMPersonView] WHERE [UserId]=@userId AND [Id] IN (SELECT [Id] FROM #DuplicatePersonIds);";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        var people = new List<DuplicatePreviewPerson>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        string Text(int index) => reader.IsDBNull(index) ? "" : reader.GetString(index);
        int Number(int index) => reader.IsDBNull(index) ? 0 : reader.GetInt32(index);
        while (await reader.ReadAsync(ct))
            people.Add(new DuplicatePreviewPerson(Number(0), Number(1), Text(2), Text(3), Text(4), Number(5), Number(6), Text(7)));
        return people;
    }
}

public sealed class DuplicatePreviewService
{
    private readonly DriveExportService _exports;
    private readonly IDuplicatePreviewSource _source;
    public DuplicatePreviewService(DriveExportService exports, IDuplicatePreviewSource source) { _exports = exports; _source = source; }
    public async Task<DuplicatePreviewResult> Preview(ExportIdentity owner, string connectionId, string fileId, CancellationToken ct)
    {
        var file = await _exports.ReadDuplicateCsv(owner, connectionId, fileId, ct);
        var report = DuplicatePreviewCsv.Read(file.Content, ct);
        var rows = report.Rows;
        var ids = rows.Select(r => r.PersonRowId).Distinct().ToArray();
        var people = ids.Length == 0 ? new Dictionary<int, DuplicatePreviewPerson>()
            : (await _source.Find(owner.UserId, ids, ct)).ToDictionary(p => p.Id);
        return new DuplicatePreviewResult(file.Id, file.Name, report.ReportType, true, rows.Count, Groups(rows, people))
        { ContentHash = Convert.ToHexString(SHA256.HashData(file.Content)) };
    }
    internal static IReadOnlyList<DuplicatePreviewGroup> Groups(IReadOnlyList<DuplicateCsvRow> rows, IReadOnlyDictionary<int, DuplicatePreviewPerson> people)
    {
        var ids = rows.Select(r => r.PersonRowId).Distinct();
        if (ids.Any(id => !people.ContainsKey(id)))
            throw new ExportException("One or more person IDs were not found in your records. Check FTMPersonView.Id values.");
        var groups = new List<DuplicatePreviewGroup>();
        var combinations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in rows.GroupBy(r => r.GroupId))
        {
            if (group.Count() < 2 || group.Select(r => r.PersonRowId).Distinct().Count() != group.Count())
                throw new ExportException("Each match group needs at least two distinct people.");
            var members = group.Select(r => people[r.PersonRowId]).ToArray();
            if (members.Any(p => string.IsNullOrWhiteSpace(p.Origin))
                || members.Select(p => p.Origin).Distinct(StringComparer.Ordinal).Count() != members.Length)
                throw new ExportException("Each match group must contain one person per named tree.");
            var key = JsonSerializer.Serialize(members.Select(p => p.Origin).OrderBy(s => s, StringComparer.Ordinal));
            if (!combinations.Add(key)) throw new ExportException("The CSV contains more than one representative for the same combination of trees.");
            if (members.Any(p => p.Origin.Contains("|mat", StringComparison.OrdinalIgnoreCase))
                && members.Any(p => p.Origin.Contains("|pat", StringComparison.OrdinalIgnoreCase)))
                throw new ExportException("A match group cannot combine opposing maternal and paternal trees.");
            groups.Add(new DuplicatePreviewGroup(group.Key, members.Max(p => p.YearStart), members));
        }
        return groups;
    }
}
