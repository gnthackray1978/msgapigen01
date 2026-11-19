using System.Data;
using System.Globalization;
using ConfigHelper;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using Microsoft.Data.SqlClient;

namespace MSGSharedData.Data.Imports;

public record PersonCsvImportResult(int ImportId, long RowsImported);

/// <summary>
/// Stages bounded batches on one connection; publishes the import, people and trees in one transaction.
/// CSV person and parent IDs are remapped within each tree to the allocated database IDs.
/// </summary>
public sealed class PersonCsvImporter
{
    private readonly string _connectionString;
    public PersonCsvImporter(IMSGConfigHelper config) => _connectionString = config.MSGGenDB01;

    private static readonly string[] Columns =
    {
        "FirstName", "Surname", "YearStart", "YearEnd", "Location", "Lat", "Lng", "AltLocationDesc",
        "AltLocation", "AltLat", "AltLong", "Origin", "PersonId", "FatherId", "MotherId", "DirectAncestor",
        "LocationsCached", "RootPerson", "LinkNode", "LinkedLocations", "SubTreeName", "CmAmount",
        "Lineage", "SegInfo", "Source", "SubGroup"
    };

    public async Task<PersonCsvImportResult> ImportAsync(Stream csv, string fileName, long? fileSize,
        int userId, CancellationToken cancellationToken)
    {
        if (userId < 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 100)
            throw new ArgumentException("A filename of 1–100 characters is required.", nameof(fileName));

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var names = string.Join(", ", Columns.Select(c => $"[{c}]"));
        // SELECT INTO inherits the actual database types and lengths. No rows touch the destination yet.
        using (var create = new SqlCommand($"SELECT TOP (0) CAST(0 AS bigint) AS [CsvRecord], {names} INTO #CsvPersons FROM [DNA].[FTMPersonView];", connection))
            await create.ExecuteNonQueryAsync(cancellationToken);

        using var batch = new DataTable();
        batch.Columns.Add("CsvRecord", typeof(long));
        var properties = Columns.Select(c => typeof(FTMPersonView).GetProperty(c)!).ToArray();
        foreach (var property in properties)
            batch.Columns.Add(property.Name, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType);
        using (var schema = new SqlCommand($"SELECT TOP (0) {names} FROM #CsvPersons;", connection))
        await using (var reader = await schema.ExecuteReaderAsync(cancellationToken))
        {
            foreach (var column in reader.GetColumnSchema())
                if (column.DataType == typeof(string) && column.ColumnSize is > 0)
                    batch.Columns[column.ColumnName!]!.MaxLength = column.ColumnSize.Value;
        }

        using var bulk = new SqlBulkCopy(connection)
        {
            DestinationTableName = "#CsvPersons", BatchSize = 2000, BulkCopyTimeout = 600
        };
        foreach (DataColumn column in batch.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        long count = 0;
        await foreach (var person in PersonCsvReader.ReadAsync(csv, cancellationToken))
        {
            var row = batch.NewRow();
            row["CsvRecord"] = ++count + 1; // Header is record 1.
            foreach (var property in properties)
            {
                var value = property.GetValue(person);
                var maxLength = batch.Columns[property.Name]!.MaxLength;
                if (value is string text && maxLength >= 0 && text.Length > maxLength)
                    throw new CsvImportException(count + 1, $"{property.Name} exceeds the database limit of {maxLength} characters.");
                row[property.Name] = value ?? DBNull.Value;
            }
            batch.Rows.Add(row);
            if (batch.Rows.Count == 2000)
            {
                await bulk.WriteToServerAsync(batch, cancellationToken);
                batch.Clear();
            }
        }
        if (count == 0) throw new CsvImportException(2, "The CSV contains no people.");
        if (batch.Rows.Count > 0) await bulk.WriteToServerAsync(batch, cancellationToken);

        using (var duplicate = new SqlCommand("SELECT TOP (1) MIN([CsvRecord]) FROM #CsvPersons GROUP BY [Origin], [PersonId] HAVING COUNT_BIG(*) > 1;", connection))
        {
            duplicate.CommandTimeout = 600;
            var record = await duplicate.ExecuteScalarAsync(cancellationToken);
            if (record != null && record != DBNull.Value)
                throw new CsvImportException(Convert.ToInt64(record), "Duplicate PersonId within the same SubTreeName.");
        }

        using var transaction = connection.BeginTransaction();
        // Lock allocation through commit because these legacy tables do not use identity columns.
        // CSV uploads serialize allocation and publication; the locks are released at commit.
        using var publish = new SqlCommand($"""
            SET XACT_ABORT ON;
            DECLARE @importId int, @lastPersonId bigint, @lastTreeId bigint, @groupId int, @lastMappingId bigint;
            SELECT @importId = ISNULL(MAX([Id]), 0) + 1 FROM [DNA].[TreeImport] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastPersonId = ISNULL(MAX([Id]), 0) FROM [DNA].[FTMPersonView] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastTreeId = ISNULL(MAX([Id]), 0) FROM [DNA].[TreeRecord] WITH (TABLOCKX, HOLDLOCK);
            SELECT @groupId = ISNULL(MAX([Id]), 0) + 1 FROM [DNA].[TreeGroups] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastMappingId = ISNULL(MAX([Id]), 0) FROM [DNA].[TreeRecordMapGroup] WITH (TABLOCKX, HOLDLOCK);
            INSERT INTO [DNA].[TreeImport] ([Id], [FileName], [FileSize], [DateImported], [Selected], [UserId], [PersonsProcessed])
            VALUES (@importId, @fileName, @fileSize, @dateImported, 0, @userId, @processed);
            SELECT [CsvRecord], [Origin], [PersonId] AS [OriginalPersonId],
                CAST(@lastPersonId + ROW_NUMBER() OVER (ORDER BY [CsvRecord]) AS int) AS [NewPersonId]
            INTO #CsvPersonIds FROM #CsvPersons;
            CREATE UNIQUE CLUSTERED INDEX IX_CsvPersonIds ON #CsvPersonIds ([Origin], [OriginalPersonId]);
            UPDATE person
            SET [PersonId] = ownId.[NewPersonId],
                [FatherId] = ISNULL(father.[NewPersonId], 0),
                [MotherId] = ISNULL(mother.[NewPersonId], 0)
            FROM #CsvPersons AS person
            JOIN #CsvPersonIds AS ownId ON ownId.[Origin] = person.[Origin] AND ownId.[OriginalPersonId] = person.[PersonId]
            LEFT JOIN #CsvPersonIds AS father ON father.[Origin] = person.[Origin] AND father.[OriginalPersonId] = person.[FatherId]
            LEFT JOIN #CsvPersonIds AS mother ON mother.[Origin] = person.[Origin] AND mother.[OriginalPersonId] = person.[MotherId];
            INSERT INTO [DNA].[FTMPersonView] ([Id], [ImportId], [UserId], {names})
            SELECT [PersonId], @importId, @userId, {names}
            FROM #CsvPersons;
            INSERT INTO [DNA].[TreeRecord] ([Id], [Name], [Origin], [PersonCount], [CM], [Located], [ImportId], [UserId])
            SELECT @lastTreeId + ROW_NUMBER() OVER (ORDER BY tree.[Origin]), tree.[Origin], '', tree.[PersonCount],
                CAST(COALESCE(firstPerson.[CmAmount], 0) AS int), 0, @importId, @userId
            FROM (
                SELECT [Origin], COUNT(*) AS [PersonCount], MIN([CsvRecord]) AS [FirstRecord]
                FROM #CsvPersons GROUP BY [Origin]
            ) AS tree
            JOIN #CsvPersons AS firstPerson ON firstPerson.[CsvRecord] = tree.[FirstRecord];
            INSERT INTO [DNA].[TreeGroups] ([Id], [GroupName], [ImportId], [UserId])
            VALUES (@groupId, @fileName, @importId, @userId);
            INSERT INTO [DNA].[TreeRecordMapGroup] ([Id], [TreeName], [TreeId], [GroupName], [GroupId], [ImportId], [UserId])
            SELECT @lastMappingId + ROW_NUMBER() OVER (ORDER BY [Id]), [Name], [Id], @fileName, @groupId, @importId, @userId
            FROM [DNA].[TreeRecord] WHERE [ImportId] = @importId AND [UserId] = @userId;
            SELECT @importId;
            """, connection, transaction) { CommandTimeout = 600 };
        publish.Parameters.Add("@fileName", SqlDbType.NVarChar, 100).Value = fileName;
        publish.Parameters.AddWithValue("@fileSize", fileSize?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
        publish.Parameters.AddWithValue("@dateImported", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        publish.Parameters.AddWithValue("@processed", DateTime.UtcNow);
        publish.Parameters.AddWithValue("@userId", userId);
        var importId = Convert.ToInt32(await publish.ExecuteScalarAsync(cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        return new PersonCsvImportResult(importId, count);
    }
}
