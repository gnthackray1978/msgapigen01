using System.Data;
using System.Globalization;
using ConfigHelper;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using Microsoft.Data.SqlClient;

namespace MSGSharedData.Data.Imports;

public record PersonCsvImportResult(int ImportId, long RowsImported)
{
    public bool UpdatedExisting { get; init; }
    public int ReusedTrees { get; init; }
    public int NewTrees { get; init; }
    public int InactiveTrees { get; init; }
    public int ReactivatedTrees { get; init; }
}

public record CsvImportTarget(int Id, string FileName, int ActiveTrees);

public sealed class CsvUpdateException(string message, int statusCode = 409) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Stages bounded batches on one connection; publishes the import, people and trees in one transaction.
/// CSV person and parent IDs are remapped within each tree to the allocated database IDs.
/// Replacements retain tree identity and curated metadata; missing trees remain inactive.
/// </summary>
public sealed class PersonCsvImporter
{
    private readonly string _connectionString;
    public PersonCsvImporter(IMSGConfigHelper config) => _connectionString = config.MSGGenDB01;

    public async Task<IReadOnlyList<CsvImportTarget>> ImportsAsync(int userId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT i.[Id],i.[FileName],COUNT(t.[Id]) FROM [DNA].[TreeImport] i "
            + "LEFT JOIN [DNA].[TreeRecord] t ON t.[ImportId]=i.[Id] AND t.[UserId]=i.[UserId] AND t.[IsActive]=1 "
            + "WHERE i.[UserId]=@userId AND LOWER(i.[FileName]) LIKE '%.csv' GROUP BY i.[Id],i.[FileName] ORDER BY i.[Id] DESC;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        var result = new List<CsvImportTarget>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2)));
        return result;
    }

    private static readonly string[] Columns =
    {
        "FirstName", "Surname", "YearStart", "YearEnd", "Location", "Lat", "Lng", "AltLocationDesc",
        "AltLocation", "AltLat", "AltLong", "Origin", "PersonId", "FatherId", "MotherId", "DirectAncestor",
        "LocationsCached", "RootPerson", "LinkNode", "LinkedLocations", "SubTreeName", "CmAmount",
        "Lineage", "SegInfo", "Source", "SubGroup"
    };

    public async Task<PersonCsvImportResult> ImportAsync(Stream csv, string fileName, long? fileSize,
        int userId, CancellationToken cancellationToken, int? replaceImportId = null)
    {
        if (userId < 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (replaceImportId is <= 0) throw new ArgumentOutOfRangeException(nameof(replaceImportId));
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 100)
            throw new ArgumentException("A filename of 1–100 characters is required.", nameof(fileName));

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        if (replaceImportId.HasValue)
        {
            using var target = new SqlCommand("SELECT COUNT(*) FROM [DNA].[TreeImport] WHERE [Id]=@id AND [UserId]=@userId AND LOWER([FileName]) LIKE '%.csv';", connection);
            target.Parameters.Add("@id", SqlDbType.Int).Value = replaceImportId.Value;
            target.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
            if (Convert.ToInt32(await target.ExecuteScalarAsync(cancellationToken)) != 1)
                throw new CsvUpdateException("The selected CSV import was not found in your records.", 404);
        }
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
            SET NOCOUNT ON;
            DECLARE @importId int, @lastPersonId bigint, @lastTreeId bigint, @groupId int, @lastMappingId bigint,
                @oldFileName nvarchar(100), @reused int=0, @added int=0, @reactivated int=0, @dupeLock int;
            -- Use the same duplicate-table-before-people lock order as duplicate-list replacement.
            IF @replaceImportId IS NOT NULL
                SELECT @dupeLock = ISNULL(MAX([ID]),0) FROM [DNA].[DupeEntries] WITH (TABLOCKX,HOLDLOCK);
            SELECT @importId = ISNULL(MAX([Id]), 0) + 1 FROM [DNA].[TreeImport] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastPersonId = ISNULL(MAX([Id]), 0) FROM [DNA].[FTMPersonView] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastTreeId = ISNULL(MAX([Id]), 0) FROM [DNA].[TreeRecord] WITH (TABLOCKX, HOLDLOCK);
            SELECT @groupId = ISNULL(MAX([Id]), 0) + 1 FROM [DNA].[TreeGroups] WITH (TABLOCKX, HOLDLOCK);
            SELECT @lastMappingId = ISNULL(MAX([Id]), 0) FROM [DNA].[TreeRecordMapGroup] WITH (TABLOCKX, HOLDLOCK);
            IF @replaceImportId IS NULL
            BEGIN
                INSERT INTO [DNA].[TreeImport] ([Id], [FileName], [FileSize], [DateImported], [Selected], [UserId], [PersonsProcessed])
                VALUES (@importId, @fileName, @fileSize, @dateImported, 0, @userId, @processed);
                INSERT INTO [DNA].[TreeGroups] ([Id], [GroupName], [ImportId], [UserId])
                VALUES (@groupId, @fileName, @importId, @userId);
            END
            ELSE
            BEGIN
                SET @importId=@replaceImportId;
                SELECT @oldFileName=[FileName] FROM [DNA].[TreeImport]
                WHERE [Id]=@importId AND [UserId]=@userId AND LOWER([FileName]) LIKE '%.csv';
                IF @oldFileName IS NULL THROW 51001, 'The selected CSV import was not found in your records.', 1;
                IF EXISTS (SELECT 1 FROM [DNA].[TreeRecord] WHERE [ImportId]=@importId AND [UserId]=@userId
                    GROUP BY LTRIM(RTRIM([Name])) HAVING COUNT(*)>1)
                    THROW 51002, 'This import has multiple tree records with the same name. Resolve them before updating.', 1;
                IF (SELECT COUNT(*) FROM [DNA].[TreeGroups] WHERE [ImportId]=@importId AND [UserId]=@userId AND [GroupName]=@oldFileName)>1
                    THROW 51002, 'This import has multiple source groups. Resolve them before updating.', 1;

                SELECT [Id] INTO #OldPersonIds FROM [DNA].[FTMPersonView] WHERE [ImportId]=@importId AND [UserId]=@userId;
                SELECT DISTINCT [Ident] INTO #AffectedDupeGroups FROM [DNA].[DupeEntries]
                    WHERE [UserId]=@userId AND ([ImportId]=@importId OR [PersonID] IN (SELECT [Id] FROM #OldPersonIds)) AND [Ident] IS NOT NULL;
                SELECT DISTINCT [ImportId] INTO #AffectedDupeImports FROM [DNA].[DupeEntries]
                    WHERE [UserId]=@userId AND ([ImportId]=@importId OR [Ident] IN (SELECT [Ident] FROM #AffectedDupeGroups));
                DELETE FROM [DNA].[DupeEntries] WHERE [UserId]=@userId
                    AND ([ImportId]=@importId OR [PersonID] IN (SELECT [Id] FROM #OldPersonIds) OR [Ident] IN (SELECT [Ident] FROM #AffectedDupeGroups));
                UPDATE [DNA].[TreeImport] SET [DupesProcessed]=NULL WHERE [UserId]=@userId AND [Id] IN (SELECT [ImportId] FROM #AffectedDupeImports);
                DELETE FROM [DNA].[Relationships] WHERE [ImportId]=@importId AND [UserId]=@userId;
                DELETE FROM [DNA].[PersonOrigins] WHERE [ImportId]=@importId AND [UserId]=@userId;
                DELETE FROM [DNA].[FTMPersonView] WHERE [ImportId]=@importId AND [UserId]=@userId;
                UPDATE [DNA].[TreeImport] SET [FileName]=@fileName,[FileSize]=@fileSize,[DateImported]=@dateImported,
                    [PersonsProcessed]=@processed,[DupesProcessed]=NULL,[MissingLocationsProcessed]=NULL,[GeocodingProcessed]=NULL,[CCProcessed]=NULL
                    WHERE [Id]=@importId AND [UserId]=@userId;

                DECLARE @existingGroup int;
                SELECT @existingGroup=[Id] FROM [DNA].[TreeGroups] WHERE [ImportId]=@importId AND [UserId]=@userId AND [GroupName]=@oldFileName;
                IF @existingGroup IS NULL
                    INSERT INTO [DNA].[TreeGroups] ([Id],[GroupName],[ImportId],[UserId]) VALUES (@groupId,@fileName,@importId,@userId);
                ELSE
                BEGIN
                    SET @groupId=@existingGroup;
                    UPDATE [DNA].[TreeGroups] SET [GroupName]=@fileName WHERE [Id]=@groupId AND [ImportId]=@importId AND [UserId]=@userId;
                    UPDATE [DNA].[TreeRecordMapGroup] SET [GroupName]=@fileName WHERE [GroupId]=@groupId AND [ImportId]=@importId AND [UserId]=@userId;
                END
            END;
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
            SELECT tree.[Origin] AS [Name], tree.[PersonCount], CAST(COALESCE(firstPerson.[CmAmount],0) AS int) AS [CM]
            INTO #CsvTrees FROM (SELECT [Origin],COUNT(*) AS [PersonCount],MIN([CsvRecord]) AS [FirstRecord] FROM #CsvPersons GROUP BY [Origin]) tree
            JOIN #CsvPersons firstPerson ON firstPerson.[CsvRecord]=tree.[FirstRecord];
            SELECT @reused=COUNT(*),@reactivated=COALESCE(SUM(CASE WHEN oldTree.[IsActive]=0 THEN 1 ELSE 0 END),0)
                FROM [DNA].[TreeRecord] oldTree JOIN #CsvTrees tree ON tree.[Name]=LTRIM(RTRIM(oldTree.[Name]))
                WHERE oldTree.[ImportId]=@importId AND oldTree.[UserId]=@userId;
            UPDATE oldTree SET [IsActive]=0,[PersonCount]=0 FROM [DNA].[TreeRecord] oldTree
                WHERE oldTree.[ImportId]=@importId AND oldTree.[UserId]=@userId;
            UPDATE oldTree SET [Name]=tree.[Name],[PersonCount]=tree.[PersonCount],[CM]=tree.[CM],[IsActive]=1
                FROM [DNA].[TreeRecord] oldTree JOIN #CsvTrees tree ON tree.[Name]=LTRIM(RTRIM(oldTree.[Name]))
                WHERE oldTree.[ImportId]=@importId AND oldTree.[UserId]=@userId;
            UPDATE mapping SET [TreeName]=tree.[Name] FROM [DNA].[TreeRecordMapGroup] mapping
                JOIN [DNA].[TreeRecord] tree ON tree.[Id]=mapping.[TreeId] AND tree.[UserId]=mapping.[UserId] AND tree.[ImportId]=mapping.[ImportId]
                WHERE tree.[ImportId]=@importId AND tree.[UserId]=@userId AND tree.[IsActive]=1;
            INSERT INTO [DNA].[TreeRecord] ([Id], [Name], [Origin], [PersonCount], [CM], [Located], [ImportId], [UserId], [AncestryLink], [IsActive])
            SELECT @lastTreeId + ROW_NUMBER() OVER (ORDER BY tree.[Name]), tree.[Name], '', tree.[PersonCount],
                tree.[CM], 0, @importId, @userId, knownLink.[Url], 1
            FROM #CsvTrees AS tree
            OUTER APPLY (
                SELECT CASE WHEN COUNT(DISTINCT oldTree.[AncestryLink]) = 1 THEN MAX(oldTree.[AncestryLink]) END AS [Url]
                FROM [DNA].[TreeRecord] oldTree
                JOIN [DNA].[TreeImport] oldImport ON oldImport.[Id] = oldTree.[ImportId] AND oldImport.[UserId] = oldTree.[UserId]
                WHERE oldTree.[UserId] = @userId AND oldImport.[FileName] = @fileName
                    AND oldTree.[Name] = tree.[Name] AND NULLIF(oldTree.[AncestryLink], '') IS NOT NULL
            ) knownLink
            WHERE NOT EXISTS (SELECT 1 FROM [DNA].[TreeRecord] existingTree WHERE existingTree.[ImportId]=@importId
                AND existingTree.[UserId]=@userId AND LTRIM(RTRIM(existingTree.[Name]))=tree.[Name]);
            SET @added=@@ROWCOUNT;
            INSERT INTO [DNA].[TreeRecordMapGroup] ([Id], [TreeName], [TreeId], [GroupName], [GroupId], [ImportId], [UserId])
            SELECT @lastMappingId + ROW_NUMBER() OVER (ORDER BY [Id]), [Name], [Id], @fileName, @groupId, @importId, @userId
            FROM [DNA].[TreeRecord] tree WHERE [ImportId] = @importId AND [UserId] = @userId AND [IsActive]=1
                AND NOT EXISTS (SELECT 1 FROM [DNA].[TreeRecordMapGroup] mapping WHERE mapping.[TreeId]=tree.[Id]
                    AND mapping.[GroupId]=@groupId AND mapping.[ImportId]=@importId AND mapping.[UserId]=@userId);
            SELECT @importId,@reused,@added,(SELECT COUNT(*) FROM [DNA].[TreeRecord] WHERE [ImportId]=@importId AND [UserId]=@userId AND [IsActive]=0),@reactivated;
            """, connection, transaction) { CommandTimeout = 600 };
        publish.Parameters.Add("@fileName", SqlDbType.NVarChar, 100).Value = fileName;
        publish.Parameters.AddWithValue("@fileSize", fileSize?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
        publish.Parameters.AddWithValue("@dateImported", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        publish.Parameters.AddWithValue("@processed", DateTime.UtcNow);
        publish.Parameters.AddWithValue("@userId", userId);
        publish.Parameters.Add("@replaceImportId", SqlDbType.Int).Value = (object?)replaceImportId ?? DBNull.Value;
        PersonCsvImportResult result;
        try
        {
            await using var reader = await publish.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("The CSV import returned no result.");
            result = new PersonCsvImportResult(reader.GetInt32(0), count) { UpdatedExisting=replaceImportId.HasValue,
                ReusedTrees=reader.GetInt32(1),NewTrees=reader.GetInt32(2),InactiveTrees=reader.GetInt32(3),ReactivatedTrees=reader.GetInt32(4) };
        }
        catch (SqlException error) when (error.Number is 51001 or 51002)
        { throw new CsvUpdateException(error.Message, error.Number == 51001 ? 404 : 409); }
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
