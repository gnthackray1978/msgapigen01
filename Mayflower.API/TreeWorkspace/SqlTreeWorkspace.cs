#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using ConfigHelper;
using Microsoft.Data.SqlClient;

namespace Api.TreeWorkspace;

public sealed partial class SqlTreeWorkspace(IMSGConfigHelper config)
{
    private static SqlCommand Command(SqlConnection connection,SqlTransaction? transaction,int userId,string sql)
    {
        var command=connection.CreateCommand();command.Transaction=transaction;command.CommandTimeout=180;command.CommandText=sql;
        command.Parameters.Add("@userId",SqlDbType.Int).Value=userId;return command;
    }
    private static string Text(SqlDataReader reader,int index)=>reader.IsDBNull(index)?"":reader.GetString(index);
    private static async Task RequireTree(SqlConnection connection,SqlTransaction? transaction,int userId,int treeId,CancellationToken ct)
    {
        using var command=Command(connection,transaction,userId,"SELECT t.Id FROM DNA.TreeRecord t "
            +(transaction is null?"":"WITH(UPDLOCK,HOLDLOCK) ")
            +"JOIN DNA.TreeImport i ON i.Id=t.ImportId AND i.UserId=t.UserId WHERE t.Id=@treeId AND t.UserId=@userId;");
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;
        if(await command.ExecuteScalarAsync(ct) is null)throw new ExportException("The tree was not found in your imports.",404);
    }
    public async Task<WorkspaceSnapshot> Snapshot(int userId,bool includeInactive,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var transaction=connection.BeginTransaction(IsolationLevel.Serializable);
        using var command=Command(connection,transaction,userId,"""
            SELECT t.Id,t.ImportId,i.FileName,t.Name,t.PersonCount,t.CM,t.IsActive,t.AncestryLink
            FROM DNA.TreeRecord t JOIN DNA.TreeImport i ON i.Id=t.ImportId AND i.UserId=t.UserId
            WHERE t.UserId=@userId AND (@includeInactive=1 OR t.IsActive=1) ORDER BY t.CM DESC,t.Name,t.Id;
            SELECT Id,Name,Color FROM DNA.ResearchGroup WHERE UserId=@userId ORDER BY Name,Id;
            SELECT m.TreeId,m.GroupId FROM DNA.TreeResearchGroup m
            JOIN DNA.TreeRecord t ON t.Id=m.TreeId JOIN DNA.ResearchGroup g ON g.Id=m.GroupId
            WHERE t.UserId=@userId AND g.UserId=@userId;
            SELECT m.TreeId,g.GroupName FROM DNA.TreeRecordMapGroup m
            JOIN DNA.TreeRecord t ON t.Id=m.TreeId AND t.UserId=m.UserId AND t.ImportId=m.ImportId
            JOIN DNA.TreeGroups g ON g.Id=m.GroupId AND g.UserId=m.UserId AND g.ImportId=m.ImportId
            WHERE t.UserId=@userId;
            SELECT p.ImportId,p.Origin,p.Location,p.AltLocation,p.AltLocationDesc,COUNT_BIG(*)
            FROM DNA.FTMPersonView p WHERE p.UserId=@userId AND EXISTS (
                SELECT 1 FROM DNA.TreeRecord t WHERE t.UserId=@userId AND t.ImportId=p.ImportId AND t.Name=p.Origin
                    AND (@includeInactive=1 OR t.IsActive=1))
            GROUP BY p.ImportId,p.Origin,p.Location,p.AltLocation,p.AltLocationDesc;
            SELECT s.TreeId,COUNT(*) FROM DNA.TreeDnaSegment s JOIN DNA.TreeRecord t ON t.Id=s.TreeId
            WHERE t.UserId=@userId AND s.UserId=@userId GROUP BY s.TreeId;
            """);
        command.Parameters.Add("@includeInactive",SqlDbType.Bit).Value=includeInactive;
        var trees=new List<WorkspaceTree>();var groups=new List<ResearchGroup>();
        var counts=new Dictionary<(int,string),Dictionary<string,int>>();var located=new Dictionary<(int,string),int>();
        static (int,string) Key(int importId,string name)=>(importId,name.Trim().ToUpperInvariant());
        await using(var reader=await command.ExecuteReaderAsync(ct))
        {
            while(await reader.ReadAsync(ct))trees.Add(new(reader.GetInt32(0),reader.GetInt32(1),Text(reader,2),Text(reader,3),reader.GetInt32(4),reader.GetInt32(5),reader.GetBoolean(6),reader.IsDBNull(7)?null:reader.GetString(7)));
            var byId=trees.ToDictionary(tree=>tree.Id);
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))groups.Add(new(reader.GetInt32(0),reader.GetString(1),reader.GetString(2)));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))if(byId.TryGetValue(reader.GetInt32(0),out var tree))tree.GroupIds.Add(reader.GetInt32(1));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))if(byId.TryGetValue(reader.GetInt32(0),out var tree))tree.FileGroups.Add(Text(reader,1));
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))
            {
                var key=Key(reader.GetInt32(0),Text(reader,1));
                var names=CountyRecognition.ForPerson(Text(reader,2),Text(reader,3),Text(reader,4));
                var people=checked((int)reader.GetInt64(5));
                if(names.Count==0)continue;
                if(!counts.TryGetValue(key,out var perCounty)){perCounty=new();counts[key]=perCounty;}
                located[key]=located.GetValueOrDefault(key)+people;
                foreach(var name in names)perCounty[name]=perCounty.GetValueOrDefault(name)+people;
            }
            await reader.NextResultAsync(ct);
            while(await reader.ReadAsync(ct))if(byId.TryGetValue(reader.GetInt32(0),out var tree))tree.SegmentCount=reader.GetInt32(1);
        }
        await transaction.CommitAsync(ct);
        foreach(var tree in trees)
        {
            var key=Key(tree.ImportId,tree.Name);tree.LocatedPeople=located.GetValueOrDefault(key);
            if(counts.TryGetValue(key,out var perCounty))tree.Counties.AddRange(perCounty.OrderByDescending(pair=>pair.Value).ThenBy(pair=>pair.Key).Select(pair=>new CountyCount(pair.Key,pair.Value)));
        }
        return new(trees,groups);
    }
    public async Task<WorkspaceDetail> Detail(int userId,int treeId,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var transaction=connection.BeginTransaction(IsolationLevel.Serializable);
        await RequireTree(connection,transaction,userId,treeId,ct);
        var segments=await ReadSegments(connection,transaction,userId,treeId,null,true,ct);
        using var command=Command(connection,transaction,userId,"""
            SELECT DISTINCT TOP(20) p.SegInfo FROM DNA.FTMPersonView p
            JOIN DNA.TreeRecord t ON t.ImportId=p.ImportId AND t.Name=p.Origin AND t.UserId=p.UserId
            WHERE t.Id=@treeId AND t.UserId=@userId AND NULLIF(LTRIM(RTRIM(p.SegInfo)),'') IS NOT NULL ORDER BY p.SegInfo;
            SELECT Notes FROM DNA.TreeRecord WHERE Id=@treeId AND UserId=@userId;
            """);
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;
        var notes=new List<string>();var treeNotes="";
        await using(var reader=await command.ExecuteReaderAsync(ct))
        {
            while(await reader.ReadAsync(ct))notes.Add(reader.GetString(0));
            await reader.NextResultAsync(ct);
            if(await reader.ReadAsync(ct))treeNotes=Text(reader,0);
        }
        await transaction.CommitAsync(ct);return new(segments,notes,treeNotes);
    }
    public async Task<IReadOnlyList<TreeSegment>> Map(int userId,int? importId,bool includeInactive,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        return await ReadSegments(connection,null,userId,null,importId,includeInactive,ct);
    }
    private static async Task<List<TreeSegment>> ReadSegments(SqlConnection connection,SqlTransaction? transaction,int userId,int? treeId,int? importId,bool includeInactive,CancellationToken ct)
    {
        using var command=Command(connection,transaction,userId,"""
            SELECT TOP(50001) s.Id,s.TreeId,t.Name,s.Chromosome,s.StartBp,s.EndBp,s.Centimorgans,s.GenomeBuild,s.Side,s.Source,s.Notes
            FROM DNA.TreeDnaSegment s JOIN DNA.TreeRecord t ON t.Id=s.TreeId AND t.UserId=s.UserId
            JOIN DNA.TreeImport i ON i.Id=t.ImportId AND i.UserId=t.UserId
            WHERE t.UserId=@userId AND (@treeId IS NULL OR t.Id=@treeId) AND (@importId IS NULL OR t.ImportId=@importId)
                AND (@includeInactive=1 OR t.IsActive=1) ORDER BY s.Chromosome,s.StartBp,s.Id;
            """);
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=(object?)treeId??DBNull.Value;
        command.Parameters.Add("@importId",SqlDbType.Int).Value=(object?)importId??DBNull.Value;
        command.Parameters.Add("@includeInactive",SqlDbType.Bit).Value=includeInactive;
        var rows=new List<TreeSegment>();
        await using var reader=await command.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))rows.Add(new(reader.GetInt32(0),reader.GetInt32(1),Text(reader,2),reader.GetInt32(3),reader.GetInt32(4),reader.GetInt32(5),reader.GetDecimal(6),Text(reader,7),Text(reader,8),Text(reader,9),Text(reader,10)));
        if(rows.Count>50000)throw new ExportException("Choose an import to narrow the segment map.");return rows;
    }
}
