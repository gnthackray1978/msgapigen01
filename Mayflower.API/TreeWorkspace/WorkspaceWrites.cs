#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using Microsoft.Data.SqlClient;

namespace Api.TreeWorkspace;

public sealed partial class SqlTreeWorkspace
{
    public async Task<TreeNotes> SaveNotes(int userId,int treeId,string? notes,CancellationToken ct)
    {
        notes=WorkspaceValidation.Notes(notes);
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var command=Command(connection,null,userId,"""
            UPDATE t SET Notes=@notes OUTPUT inserted.Notes FROM DNA.TreeRecord t
            JOIN DNA.TreeImport i ON i.Id=t.ImportId AND i.UserId=t.UserId
            WHERE t.Id=@treeId AND t.UserId=@userId;
            """);
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;
        command.Parameters.Add("@notes",SqlDbType.NVarChar,-1).Value=notes;
        if(await command.ExecuteScalarAsync(ct) is not string saved)throw new ExportException("The tree was not found in your imports.",404);
        return new(treeId,saved);
    }
    public async Task<ResearchGroup> SaveGroup(int userId,int? groupId,string name,string color,CancellationToken ct)
    {
        (name,color)=WorkspaceValidation.Group(name,color);
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var command=Command(connection,null,userId,groupId.HasValue
            ?"UPDATE DNA.ResearchGroup SET Name=@name,Color=@color OUTPUT inserted.Id WHERE Id=@groupId AND UserId=@userId;"
            :"INSERT INTO DNA.ResearchGroup (UserId,Name,Color) OUTPUT inserted.Id VALUES (@userId,@name,@color);");
        command.Parameters.Add("@groupId",SqlDbType.Int).Value=(object?)groupId??DBNull.Value;
        command.Parameters.Add("@name",SqlDbType.NVarChar,150).Value=name;command.Parameters.Add("@color",SqlDbType.VarChar,7).Value=color;
        try
        {
            var id=await command.ExecuteScalarAsync(ct);if(id is null)throw new ExportException("The research group was not found.",404);
            return new(Convert.ToInt32(id),name,color);
        }
        catch(SqlException error)when(error.Number is 2601 or 2627){throw new ExportException("You already have a research group with that name.",409);}
    }
    public async Task DeleteGroup(int userId,int groupId,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var command=Command(connection,null,userId,"DELETE FROM DNA.ResearchGroup WHERE Id=@groupId AND UserId=@userId;");
        command.Parameters.Add("@groupId",SqlDbType.Int).Value=groupId;
        if(await command.ExecuteNonQueryAsync(ct)!=1)throw new ExportException("The research group was not found.",404);
    }
    public async Task<GroupMembership> SetMembership(int userId,int treeId,int groupId,bool member,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var transaction=connection.BeginTransaction(IsolationLevel.Serializable);
        await RequireTree(connection,transaction,userId,treeId,ct);
        using var command=Command(connection,transaction,userId,"SELECT Id FROM DNA.ResearchGroup WITH(UPDLOCK,HOLDLOCK) WHERE Id=@groupId AND UserId=@userId;");
        command.Parameters.Add("@groupId",SqlDbType.Int).Value=groupId;command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;
        if(await command.ExecuteScalarAsync(ct) is null)throw new ExportException("The research group was not found.",404);
        command.CommandText=member
            ?"IF NOT EXISTS(SELECT 1 FROM DNA.TreeResearchGroup WHERE TreeId=@treeId AND GroupId=@groupId) INSERT INTO DNA.TreeResearchGroup(TreeId,GroupId) VALUES(@treeId,@groupId);"
            :"DELETE FROM DNA.TreeResearchGroup WHERE TreeId=@treeId AND GroupId=@groupId;";
        await command.ExecuteNonQueryAsync(ct);await transaction.CommitAsync(ct);return new(treeId,groupId,member);
    }
    public async Task<TreeSegment> SaveSegment(int userId,int treeId,int? segmentId,SegmentInput input,CancellationToken ct)
    {
        input=WorkspaceValidation.Segment(input);
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var transaction=connection.BeginTransaction(IsolationLevel.Serializable);
        await RequireTree(connection,transaction,userId,treeId,ct);
        using var command=Command(connection,transaction,userId,segmentId.HasValue?"""
            UPDATE DNA.TreeDnaSegment SET Chromosome=@chr,StartBp=@start,EndBp=@end,Centimorgans=@cm,
                GenomeBuild=@build,Side=@side,Source=@source,Notes=@notes OUTPUT inserted.Id
                WHERE Id=@segmentId AND TreeId=@treeId AND UserId=@userId;
            """:"""
            INSERT INTO DNA.TreeDnaSegment(TreeId,UserId,Chromosome,StartBp,EndBp,Centimorgans,GenomeBuild,Side,Source,Notes)
            OUTPUT inserted.Id VALUES(@treeId,@userId,@chr,@start,@end,@cm,@build,@side,@source,@notes);
            """);
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;command.Parameters.Add("@segmentId",SqlDbType.Int).Value=(object?)segmentId??DBNull.Value;
        command.Parameters.Add("@chr",SqlDbType.Int).Value=input.Chromosome;command.Parameters.Add("@start",SqlDbType.Int).Value=input.StartBp;command.Parameters.Add("@end",SqlDbType.Int).Value=input.EndBp;
        var cm=command.Parameters.Add("@cm",SqlDbType.Decimal);cm.Precision=9;cm.Scale=3;cm.Value=input.Centimorgans;
        command.Parameters.Add("@build",SqlDbType.VarChar,6).Value=input.GenomeBuild;command.Parameters.Add("@side",SqlDbType.VarChar,10).Value=input.Side;
        command.Parameters.Add("@source",SqlDbType.NVarChar,200).Value=input.Source;command.Parameters.Add("@notes",SqlDbType.NVarChar,1000).Value=input.Notes;
        try
        {
            var saved=await command.ExecuteScalarAsync(ct);if(saved is null)throw new ExportException("The segment was not found for this tree.",404);
            var id=Convert.ToInt32(saved);
            var rows=await ReadSegments(connection,transaction,userId,treeId,null,true,ct);
            var result=rows.Find(segment=>segment.Id==id)??throw new ExportException("The segment could not be retained; no changes were saved.",409);
            await transaction.CommitAsync(ct);return result;
        }
        catch(SqlException error)when(error.Number is 2601 or 2627){throw new ExportException("That chromosome, position, build and side are already recorded for this tree.",409);}
    }
    public async Task DeleteSegment(int userId,int treeId,int segmentId,CancellationToken ct)
    {
        await using var connection=new SqlConnection(config.MSGGenDB01);await connection.OpenAsync(ct);
        using var command=Command(connection,null,userId,"""
            DELETE s FROM DNA.TreeDnaSegment s JOIN DNA.TreeRecord t ON t.Id=s.TreeId AND t.UserId=s.UserId
            JOIN DNA.TreeImport i ON i.Id=t.ImportId AND i.UserId=t.UserId
            WHERE s.Id=@segmentId AND s.TreeId=@treeId AND s.UserId=@userId;
            """);
        command.Parameters.Add("@treeId",SqlDbType.Int).Value=treeId;command.Parameters.Add("@segmentId",SqlDbType.Int).Value=segmentId;
        if(await command.ExecuteNonQueryAsync(ct)!=1)throw new ExportException("The segment was not found for this tree.",404);
    }
}
