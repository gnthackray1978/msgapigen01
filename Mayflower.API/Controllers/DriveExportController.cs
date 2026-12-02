#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Api.Controllers;

[ApiController]
[Route("exports/drive")]
[Authorize(AuthenticationSchemes = ExportRegistration.Scheme)]
public sealed class DriveExportController : ControllerBase
{
    private readonly DriveExportOptions _options;
    private readonly ExportStore _store;
    private readonly DriveExportService _service;
    public DriveExportController(DriveExportOptions options, ExportStore store, DriveExportService service)
    { _options = options; _store = store; _service = service; }

    private IActionResult Guard(Func<ExportIdentity, IActionResult> action)
    {
        try { _service.RequireConfigured(); return action(_options.Resolve(User)); }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
    }
    [AllowAnonymous, HttpGet("config")]
    public IActionResult Configuration() => Ok(new { configured = _options.Configured,
        message = _options.Configured ? "" : "Drive export needs server setup. See docs/DriveExportSetup.md." });

    [HttpGet("connection")]
    public IActionResult Connection() => Guard(owner =>
    {
        var connection = _store.Connection(owner.Subject);
        if (connection?.UserId != owner.UserId) connection = null;
        var latest = _store.Latest(owner.Subject);
        var successful = _store.LatestCompleted(owner.Subject);
        return Ok(new { connected = connection != null && connection.UserId == owner.UserId,
            connectionId = connection?.Version, email = connection?.Email, folderUrl = connection?.FolderUrl,
            latest = latest?.UserId == owner.UserId ? latest.PublicView() : null,
            lastSuccessful = successful?.UserId == owner.UserId ? successful.PublicView() : null });
    });
    [HttpPost("connection/start")]
    public IActionResult Start() => Guard(owner => Ok(new { authorizationUrl = _service.Start(owner) }));

    [AllowAnonymous, HttpGet("connection/callback")]
    public async Task<IActionResult> Callback([FromQuery] string state = "", [FromQuery] string? code = null, CancellationToken cancellationToken = default)
    {
        if (!DriveExportOptions.ValidWebUri(_options.ReturnUri)) return BadRequest(new { error = "Export return URL is not configured." });
        var result = "connected";
        try { await _service.Finish(state, code, cancellationToken); }
        catch (Exception) { result = "failed"; }
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Redirect(QueryHelpers.AddQueryString(_options.ReturnUri, "driveExport", result));
    }
    [HttpDelete("connection")]
    public IActionResult Disconnect() => Guard(owner => { _store.Disconnect(owner.Subject); return NoContent(); });

    public record StartExport(Guid RequestId, string ConnectionId);
    [HttpPost]
    public IActionResult Export([FromBody] StartExport request) => Guard(owner =>
    {
        if (string.IsNullOrEmpty(request.ConnectionId)) throw new ExportException("Refresh the export connection before exporting.");
        var job = _service.Queue(owner, request.RequestId, request.ConnectionId);
        return Accepted($"/exports/drive/{job.Id}", job.PublicView());
    });
    [HttpGet("{id:guid}")]
    public IActionResult Status(Guid id) => Guard(owner =>
        _store.Job(owner.Subject, id) is { } job && job.UserId == owner.UserId ? Ok(job.PublicView()) : NotFound());
}
