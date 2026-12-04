#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Data;
using Api.DriveExports;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Api.AncestryLinks;

// These links are deliberately read through an owner-scoped API, not the legacy public tree query.
public sealed class SqlAncestryLinkStore(IMSGConfigHelper config) : IAncestryLinkStore
{
    public async Task<IReadOnlyList<AncestryImport>> Imports(int userId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(config.MSGGenDB01); await connection.OpenAsync(ct);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT i.[Id],i.[FileName],COUNT(t.[Id]) FROM [DNA].[TreeImport] i "
            + "LEFT JOIN [DNA].[TreeRecord] t ON t.[ImportId]=i.[Id] AND t.[UserId]=i.[UserId] AND t.[IsActive]=1 "
            + "WHERE i.[UserId]=@userId GROUP BY i.[Id],i.[FileName] ORDER BY i.[Id] DESC;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        var result = new List<AncestryImport>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetInt32(0), reader.IsDBNull(1) ? "" : reader.GetString(1), reader.GetInt32(2)));
        return result;
    }

    public async Task<IReadOnlyList<OwnedAncestryLink>> Links(int userId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(config.MSGGenDB01); await connection.OpenAsync(ct);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT [Id],[AncestryLink] FROM [DNA].[TreeRecord] WHERE [UserId]=@userId AND [AncestryLink] IS NOT NULL;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        var result = new List<OwnedAncestryLink>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetInt32(0), reader.GetString(1)));
        return result;
    }

    public async Task<IReadOnlyList<AncestryTree>> Trees(int userId, int importId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(config.MSGGenDB01); await connection.OpenAsync(ct);
        return await Read(connection, null, userId, importId, ct);
    }

    private static async Task<List<AncestryTree>> Read(SqlConnection connection, SqlTransaction? transaction,
        int userId, int importId, CancellationToken ct)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM [DNA].[TreeImport] WHERE [Id]=@importId AND [UserId]=@userId;";
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        command.Parameters.Add("@importId", SqlDbType.Int).Value = importId;
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != 1)
            throw new ExportException("The selected import was not found in your records.", 404);
        command.CommandText = "SELECT [Id],[Name],[AncestryLink] FROM [DNA].[TreeRecord] "
            + (transaction == null ? "" : "WITH (UPDLOCK,HOLDLOCK) ")
            + "WHERE [UserId]=@userId AND [ImportId]=@importId AND [IsActive]=1 ORDER BY [Id];";
        var rows = new List<AncestryTree>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetInt32(0), reader.IsDBNull(1) ? "" : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return rows;
    }

    public async Task<AncestryLinkResult> Apply(int userId, int importId, string snapshotHash, IReadOnlyList<ReadyAncestryLink> links, CancellationToken ct)
    {
        if (links.Count == 0 || links.Count > 5000 || links.Select(row => row.TreeId).Distinct().Count() != links.Count)
            throw new ExportException("Invalid Ancestry link preview.", 409);
        await using var connection = new SqlConnection(config.MSGGenDB01); await connection.OpenAsync(ct);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        var current = await Read(connection, transaction, userId, importId, ct);
        var byId = current.ToDictionary(tree => tree.Id);
        if (links.All(link => byId.TryGetValue(link.TreeId, out var tree) && tree.Name == link.TreeName && tree.AncestryLink == link.Url))
        { await transaction.CommitAsync(ct); return new(0, links.Count); }
        if (AncestryLinkService.Fingerprint(current) != snapshotHash)
            throw new ExportException("The trees or saved links changed after preview. Preview again.", 409);
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE [DNA].[TreeRecord] SET [AncestryLink]=@url WHERE [Id]=@id AND [UserId]=@userId AND [ImportId]=@importId AND ([AncestryLink] IS NULL OR [AncestryLink]='');";
        command.Parameters.Add("@id", SqlDbType.Int);
        command.Parameters.Add("@url", SqlDbType.NVarChar, 500);
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        command.Parameters.Add("@importId", SqlDbType.Int).Value = importId;
        foreach (var link in links)
        {
            if (!byId.TryGetValue(link.TreeId, out var tree) || tree.Name != link.TreeName
                || !System.Text.RegularExpressions.Regex.IsMatch(link.Url, @"\Ahttps://www\.ancestry\.co\.uk/family-tree/tree/[0-9]{1,20}/family\?cfpid=[0-9]{1,20}\z"))
                throw new ExportException("Invalid Ancestry link preview.", 409);
            command.Parameters["@id"].Value = link.TreeId; command.Parameters["@url"].Value = link.Url;
            if (await command.ExecuteNonQueryAsync(ct) != 1) throw new ExportException("A saved link changed. Preview again.", 409);
        }
        var stored = await Read(connection, transaction, userId, importId, ct);
        if (links.Any(link => stored.Single(row => row.Id == link.TreeId).AncestryLink != link.Url))
            throw new ExportException("The database did not retain the links. No links were saved.", 409);
        await transaction.CommitAsync(ct);
        return new(links.Count, 0);
    }
}
