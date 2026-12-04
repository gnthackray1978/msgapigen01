#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Api.AncestryLinks;
using Api.DriveExports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Api.Controllers;

[ApiController, Route("trees/ancestry-links")]
[Authorize(AuthenticationSchemes = ExportRegistration.Scheme)]
public sealed class AncestryLinksController(DriveExportOptions owners, IAncestryLinkStore store, AncestryLinkService service) : ControllerBase
{
    public record PreviewRequest(int ImportId, string Html);
    public record ApplyRequest(int ImportId, string PreviewToken);
    private async Task<IActionResult> Run(Func<ExportIdentity, Task<object>> action)
    {
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await action(owners.Resolve(User))); }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (InvalidDataException error) { return BadRequest(new { error = error.Message }); }
        catch (SqlException error) when (error.Number == 207)
        { return StatusCode(503, new { error = "Tree storage needs the AncestryLink and IsActive SQL updates in Mayflower.Core/Data/Sql." }); }
        catch (SqlException) { return StatusCode(503, new { error = "The database request could not complete. Preview again before retrying." }); }
    }
    [HttpGet("imports")]
    public Task<IActionResult> Imports(CancellationToken ct) => Run(async owner => await store.Imports(owner.UserId, ct));
    [HttpGet]
    public Task<IActionResult> Links(CancellationToken ct) => Run(async owner => await store.Links(owner.UserId, ct));
    [HttpPost("preview"), RequestSizeLimit(2 * 1024 * 1024)]
    public Task<IActionResult> Preview([FromBody] PreviewRequest request, CancellationToken ct)
        => Run(async owner => await service.Preview(owner, request.ImportId, request.Html, ct));
    [HttpPost("apply"), RequestSizeLimit(3 * 1024 * 1024)]
    public Task<IActionResult> Apply([FromBody] ApplyRequest request, CancellationToken ct)
        => Run(async owner => await service.Apply(owner, request.ImportId, request.PreviewToken, ct));
}
