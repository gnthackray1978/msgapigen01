using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MSGIdent;
using MSGSharedData.Data.Imports;

namespace ImportAPI.Controllers;

[ApiController]
public sealed class PersonCsvController : ControllerBase
{
    private readonly PersonCsvImporter _importer;
    private readonly IAuth _auth;

    public PersonCsvController(PersonCsvImporter importer, IAuth auth)
    {
        _importer = importer;
        _auth = auth;
    }

    /// <summary>Upload the CSV itself as the request body; no multipart/form buffering.</summary>
    [HttpPost("/data/persons/csv")]
    [Consumes("text/csv", "application/octet-stream")]
    [RequestSizeLimit(1_073_741_824)]
    public async Task<IActionResult> Upload([FromQuery] string fileName, CancellationToken cancellationToken)
    {
        var userId = _auth.GetUser();
        if (userId < 0) return Unauthorized();
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 100 ||
            fileName.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0 ||
            !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Provide a .csv filename of at most 100 characters, without a path." });

        try
        {
            var result = await _importer.ImportAsync(Request.Body, fileName, Request.ContentLength,
                userId, cancellationToken);
            return Ok(result);
        }
        catch (CsvImportException ex)
        {
            return BadRequest(new { record = ex.Record, error = ex.Message });
        }
        catch (DecoderFallbackException)
        {
            return BadRequest(new { error = "The file must contain valid UTF-8 CSV text." });
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
    }
}
