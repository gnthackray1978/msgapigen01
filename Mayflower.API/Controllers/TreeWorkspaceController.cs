#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using Api.TreeWorkspace;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Api.Controllers;

[ApiController,Route("trees/workspace"),Authorize(AuthenticationSchemes=ExportRegistration.Scheme)]
[RequestSizeLimit(32000)]
public sealed class TreeWorkspaceController(DriveExportOptions owners,SqlTreeWorkspace store):ControllerBase
{
    public record GroupRequest(string Name,string Color);
    public record MembershipRequest(bool? IsMember);
    public record NotesRequest(string? Notes);
    private async Task<IActionResult> Run(Func<int,Task<object>> action)
    {
        Response.Headers.CacheControl="no-store";
        try{return Ok(await action(owners.Resolve(User).UserId));}
        catch(ExportException error){return StatusCode(error.StatusCode,new{error=error.Message});}
        catch(SqlException error)when(error.Number is 207 or 208){return StatusCode(503,new{error="Tree workspace storage needs the SQL updates in Mayflower.Core/Data/Sql, including 20261208_AddTreeWorkspace.sql and 20261208_AddTreeRecordNotes.sql."});}
        catch(SqlException){return StatusCode(503,new{error="The tree workspace request could not be confirmed. Refresh before retrying."});}
    }
    [HttpGet]
    public Task<IActionResult> Snapshot([FromQuery]bool includeInactive,CancellationToken ct)=>Run(async user=>await store.Snapshot(user,includeInactive,ct));
    [HttpGet("reference")]
    public Task<IActionResult> Reference()=>Run(user=>Task.FromResult<object>(GenomeReference.Lengths));
    [HttpGet("{treeId:int}")]
    public Task<IActionResult> Detail(int treeId,CancellationToken ct)=>Run(async user=>await store.Detail(user,treeId,ct));
    [HttpPut("{treeId:int}/notes"),RequestSizeLimit(128000)]
    public Task<IActionResult> Notes(int treeId,NotesRequest body,CancellationToken ct)=>Run(async user=>await store.SaveNotes(user,treeId,body.Notes,ct));
    [HttpGet("segments")]
    public Task<IActionResult> Segments([FromQuery]int? importId,[FromQuery]bool includeInactive,CancellationToken ct)=>Run(async user=>await store.Map(user,importId,includeInactive,ct));
    [HttpPost("groups")]
    public Task<IActionResult> CreateGroup(GroupRequest body,CancellationToken ct)=>Run(async user=>await store.SaveGroup(user,null,body.Name,body.Color,ct));
    [HttpPut("groups/{groupId:int}")]
    public Task<IActionResult> UpdateGroup(int groupId,GroupRequest body,CancellationToken ct)=>Run(async user=>await store.SaveGroup(user,groupId,body.Name,body.Color,ct));
    [HttpDelete("groups/{groupId:int}")]
    public Task<IActionResult> DeleteGroup(int groupId,CancellationToken ct)=>Run(async user=>{await store.DeleteGroup(user,groupId,ct);return new{deleted=true};});
    [HttpPut("{treeId:int}/groups/{groupId:int}")]
    public Task<IActionResult> Membership(int treeId,int groupId,MembershipRequest body,CancellationToken ct)=>Run(async user=>{
        if(!body.IsMember.HasValue)throw new ExportException("Specify whether the tree belongs to the group.");
        return await store.SetMembership(user,treeId,groupId,body.IsMember.Value,ct);
    });
    [HttpPost("{treeId:int}/segments")]
    public Task<IActionResult> CreateSegment(int treeId,SegmentInput body,CancellationToken ct)=>Run(async user=>await store.SaveSegment(user,treeId,null,body,ct));
    [HttpPut("{treeId:int}/segments/{segmentId:int}")]
    public Task<IActionResult> UpdateSegment(int treeId,int segmentId,SegmentInput body,CancellationToken ct)=>Run(async user=>await store.SaveSegment(user,treeId,segmentId,body,ct));
    [HttpDelete("{treeId:int}/segments/{segmentId:int}")]
    public Task<IActionResult> DeleteSegment(int treeId,int segmentId,CancellationToken ct)=>Run(async user=>{await store.DeleteSegment(user,treeId,segmentId,ct);return new{deleted=true};});
}
