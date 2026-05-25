using Medical_ZKP.Services;
using Microsoft.AspNetCore.Mvc;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PdfController : ControllerBase
{
    private readonly PdfParserService _pdfParser;
    private readonly PdfSignatureVerifier _signatureVerifier;

    public PdfController(PdfParserService pdfParser, PdfSignatureVerifier signatureVerifier)
    {
        _pdfParser = pdfParser;
        _signatureVerifier = signatureVerifier;
    }

    [HttpPost("parse/bloodwork")]
    public async Task<IActionResult> ParseBloodWork(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file uploaded.");
        }

        if (!file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
            !file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("File must be a PDF.");
        }

        try
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;

            var bloodWork = _pdfParser.ExtractBloodWorkResults(stream);

            return Ok(new
            {
                Success = true,
                FileName = file.FileName,
                BloodWorkResults = bloodWork
            });
        }
        catch (Exception ex)
        {
            return Problem($"Error parsing PDF: {ex.Message}");
        }
    }

    [HttpPost("parse/all")]
    public async Task<IActionResult> ParseAll(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file uploaded.");
        }

        if (!file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
            !file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("File must be a PDF.");
        }

        try
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;

            var allData = _pdfParser.ExtractAllData(stream);

            return Ok(new
            {
                Success = true,
                FileName = file.FileName,
                Data = allData
            });
        }
        catch (Exception ex)
        {
            return Problem($"Error parsing PDF: {ex.Message}");
        }
    }

    [HttpPost("verify-signature")]
    public async Task<IActionResult> VerifySignature(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file uploaded.");
        }

        if (!file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) &&
            !file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("File must be a PDF.");
        }

        try
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;

            var result = _signatureVerifier.VerifySignatureWithDetails(stream);

            return Ok(new
            {
                FileName = file.FileName,
                SignatureVerification = result
            });
        }
        catch (Exception ex)
        {
            return Problem($"Error verifying signature: {ex.Message}");
        }
    }
}
