#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("exports/drive/duplicates")]
[Authorize(AuthenticationSchemes = ExportRegistration.Scheme)]
public sealed class DuplicatePreviewController : ControllerBase
{
    private readonly DriveExportOptions _options;
    private readonly DriveExportService _exports;
    private readonly DuplicateImportService _imports;
    public DuplicatePreviewController(DriveExportOptions options, DriveExportService exports, DuplicateImportService imports)
    { _options = options; _exports = exports; _imports = imports; }
    public record PreviewRequest(string FileId, string ConnectionId);
    public record CreateSampleRequest(string ConnectionId, Guid RequestId);
    public record ImportRequest(string FileId, string ConnectionId, string PreviewToken);

    [HttpPost("results")]
    public async Task<IActionResult> CreateResults([FromBody] CreateSampleRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await _exports.CreateDuplicateFile(_options.Resolve(User), request.ConnectionId, request.RequestId, false, cancellationToken)); }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException || (error is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        { return StatusCode(502, new { error = "The results-file request was interrupted. Retry it." }); }
    }

    [HttpPost("import")]
    public async Task<IActionResult> Import([FromBody] ImportRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await _imports.Import(_options.Resolve(User), request.ConnectionId, request.FileId, request.PreviewToken, cancellationToken)); }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (Microsoft.Data.SqlClient.SqlException) { return StatusCode(503, new { error = "The database could not complete the replacement. Preview again to check the current list before retrying." }); }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException || (error is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        { return StatusCode(502, new { error = "The import response was interrupted. Retry the import to check whether it completed." }); }
    }

    [HttpPost("sample")]
    public async Task<IActionResult> CreateSample([FromBody] CreateSampleRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var owner = _options.Resolve(User);
            return Ok(await _exports.CreateDuplicateSample(owner, request.ConnectionId, request.RequestId, cancellationToken));
        }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException || (error is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        { return StatusCode(502, new { error = "The sample-file request was interrupted. Retry with the same request identifier." }); }
    }

    [HttpPost("preview")]
    public async Task<IActionResult> Preview([FromBody] PreviewRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var owner = _options.Resolve(User);
            return Ok(await _imports.Preview(owner, request.ConnectionId, request.FileId, cancellationToken));
        }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (Microsoft.Data.SqlClient.SqlException) { return StatusCode(503, new { error = "The database could not read the preview. Retry the preview." }); }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException || (error is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        { return StatusCode(502, new { error = "The Drive preview request was interrupted. Retry the preview." }); }
    }
}
