using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Microsoft.AspNetCore.Mvc;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/[controller]")]
public class FhirController : ControllerBase
{
    private readonly FhirParserService _fhirParser;

    public FhirController(FhirParserService fhirParser)
    {
        _fhirParser = fhirParser;
    }

    [HttpPost("parse/bloodwork")]
    public async Task<IActionResult> ParseBloodWork(IFormFile? file = null)
    {
        try
        {
            var bundleJson = await ReadBundleJson(file);
            if (bundleJson == null)
                return BadRequest("Provide a FHIR Bundle as a JSON file upload or as the request body.");

            var bloodWork = _fhirParser.ExtractBloodWorkResults(bundleJson);

            return Ok(new FhirParseResponse
            {
                Success = true,
                SourceDescription = file != null ? $"FHIR Bundle file: {file.FileName}" : "FHIR Bundle (raw JSON)",
                BloodWorkResults = bloodWork
            });
        }
        catch (Exception ex)
        {
            return Problem($"Error parsing FHIR Bundle: {ex.Message}");
        }
    }

    [HttpPost("parse/all")]
    public async Task<IActionResult> ParseAll(IFormFile? file = null)
    {
        try
        {
            var bundleJson = await ReadBundleJson(file);
            if (bundleJson == null)
                return BadRequest("Provide a FHIR Bundle as a JSON file upload or as the request body.");

            var allData = _fhirParser.ExtractAllData(bundleJson);

            return Ok(new
            {
                Success = true,
                SourceDescription = file != null ? $"FHIR Bundle file: {file.FileName}" : "FHIR Bundle (raw JSON)",
                Data = allData
            });
        }
        catch (Exception ex)
        {
            return Problem($"Error parsing FHIR Bundle: {ex.Message}");
        }
    }

    private async Task<string?> ReadBundleJson(IFormFile? file)
    {
        if (file is { Length: > 0 })
        {
            using var reader = new StreamReader(file.OpenReadStream());
            return await reader.ReadToEndAsync();
        }

        using var bodyReader = new StreamReader(Request.Body);
        var body = await bodyReader.ReadToEndAsync();
        return string.IsNullOrWhiteSpace(body) ? null : body;
    }
}
