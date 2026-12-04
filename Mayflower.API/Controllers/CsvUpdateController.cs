#nullable enable
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Api.DriveExports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using MSGSharedData.Data.Imports;

namespace Api.Controllers;

[ApiController, Route("data/persons/csv")]
[Authorize(AuthenticationSchemes = ExportRegistration.Scheme)]
public sealed class CsvUpdateController(PersonCsvImporter importer, DriveExportOptions owners) : ControllerBase
{
    private async Task<IActionResult> Run(Func<ExportIdentity, Task<object>> action)
    {
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await action(owners.Resolve(User))); }
        catch (ExportException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (CsvUpdateException error) { return StatusCode(error.StatusCode, new { error = error.Message }); }
        catch (CsvImportException error) { return BadRequest(new { record = error.Record, error = error.Message }); }
        catch (DecoderFallbackException) { return BadRequest(new { error = "The file must contain valid UTF-8 CSV text." }); }
        catch (BadHttpRequestException error) when (error.StatusCode == StatusCodes.Status413PayloadTooLarge)
        { return StatusCode(StatusCodes.Status413PayloadTooLarge); }
        catch (SqlException error) when (error.Number == 207)
        { return StatusCode(503, new { error = "CSV updates need the AncestryLink and IsActive SQL updates in Mayflower.Core/Data/Sql." }); }
        catch (SqlException) { return StatusCode(503, new { error = "The CSV update could not be confirmed. Refresh the import before retrying." }); }
    }

    [HttpGet("imports")]
    public Task<IActionResult> Imports(CancellationToken ct) => Run(async owner => await importer.ImportsAsync(owner.UserId, ct));

    [HttpPut("{importId:int}"), Consumes("text/csv", "application/octet-stream"), RequestSizeLimit(1_073_741_824)]
    public Task<IActionResult> Update(int importId, [FromQuery] string fileName, CancellationToken ct)
    {
        if (importId <= 0 || string.IsNullOrWhiteSpace(fileName) || fileName.Length > 100
            || fileName.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0 || !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<IActionResult>(BadRequest(new { error = "Choose a CSV import and provide a .csv filename of at most 100 characters, without a path." }));
        return Run(async owner => await importer.ImportAsync(Request.Body, fileName, Request.ContentLength, owner.UserId, ct, importId));
    }
}
