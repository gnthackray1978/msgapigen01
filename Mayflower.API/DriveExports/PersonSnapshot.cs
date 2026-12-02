#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Api.DriveExports;

public interface IPersonSnapshotSource
{
    IAsyncEnumerable<object?[]> Rows(int userId, CancellationToken cancellationToken);
}

public sealed class SqlPersonSnapshotSource : IPersonSnapshotSource
{
    private readonly IMSGConfigHelper _config;
    public SqlPersonSnapshotSource(IMSGConfigHelper config) => _config = config;

    public async IAsyncEnumerable<object?[]> Rows(int userId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        await using var connection = new SqlConnection(_config.MSGGenDB01);
        await connection.OpenAsync(cancellationToken);
        // Hold a consistent database read only while spooling, never while uploading to Drive.
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandTimeout = 180;
        command.CommandText = $"SELECT {string.Join(",", PersonSnapshot.Columns.Select(c => $"[{c}]"))} FROM [DNA].[FTMPersonView] WHERE [UserId]=@userId ORDER BY [Id];";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        await using (var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new object[reader.FieldCount]; reader.GetValues(row); yield return row;
            }
        }
        await transaction.CommitAsync(cancellationToken);
    }
}

public static class PersonSnapshot
{
    public static readonly string[] Columns = {
        "Id", "PersonId", "ImportId", "UserId", "Origin", "FirstName", "Surname", "YearStart", "YearEnd",
        "FatherId", "MotherId", "Location", "Lat", "Lng", "LocationsCached", "AltLocationDesc", "AltLocation",
        "AltLat", "AltLong", "LinkedLocations", "DirectAncestor", "RootPerson", "LinkNode", "CmAmount",
        "Lineage", "SegInfo", "Source", "SubGroup", "SubTreeName"
    };

    public static string Field(object? value)
    {
        var text = value switch { null or DBNull => "", bool bit => bit ? "1" : "0",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture), _ => value.ToString() ?? "" };
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public static async Task<long> WriteAsync(Stream destination, IAsyncEnumerable<object?[]> rows, CancellationToken ct)
    {
        using var writer = new StreamWriter(destination, new UTF8Encoding(false), 65536, leaveOpen: true);
        writer.NewLine = "\r\n";
        await writer.WriteLineAsync(string.Join(",", Columns.Select(Field)).AsMemory(), ct);
        long count = 0;
        await foreach (var row in rows.WithCancellation(ct))
        {
            if (row.Length != Columns.Length) throw new InvalidDataException("Unexpected snapshot column count.");
            await writer.WriteLineAsync(string.Join(",", row.Select(Field)).AsMemory(), ct); count++;
        }
        await writer.FlushAsync(ct); return count;
    }

    public static object Metadata(DriveExportJob job) => new {
        schemaVersion = 1, requestedAtUtc = job.CreatedAt, exportedAtUtc = job.SnapshotAt, timeZone = "Europe/London", job.Rows, job.Bytes,
        job.FileName, csvFileUrl = job.FileUrl, scope = "All imports belonging to the website data owner",
        columns = Columns,
        fieldGuide = new {
            Id = "Database row identifier. Use this when reporting candidate duplicates.",
            PersonId = "Person identifier; CSV imports remap IDs. Older imports may reuse local identifiers.",
            ImportId = "Import provenance; include it in findings across imports.", Origin = "Subtree name on person records.",
            FatherId = "Parent person identifier. Zero means unknown; verify links within import/subtree for legacy data.",
            MotherId = "As FatherId, for the mother.", YearStart = "Start of year range; zero means unknown.", YearEnd = "End of year range; zero means unknown.",
            LocationsCached = "Primary coordinates were supplied or resolved. Explicit supplied zero coordinates are valid; unflagged zero pairs can represent missing data.",
            AltLocation = "Alternate location, described by AltLocationDesc; an unflagged alternate zero pair can represent missing coordinates.",
            flags = "Boolean fields are 1/0. Empty cells represent null/empty source values. Original place text is retained.",
            analysis = "Data is evidence for review. Duplicate candidates must cite both Ids and provenance, supporting evidence and conflicts; do not merge solely on matching names.",
            SubTreeName = "Legacy nullable field; use Origin for CSV subtree identity."
        }
    };
}
