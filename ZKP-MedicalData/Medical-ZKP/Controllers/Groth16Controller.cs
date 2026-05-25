using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Microsoft.AspNetCore.Mvc;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/[controller]")]
public class Groth16Controller : ControllerBase
{
    private readonly Groth16ProverService _prover;
    private readonly Groth16VerifierService _verifier;

    public Groth16Controller(Groth16ProverService prover, Groth16VerifierService verifier)
    {
        _prover = prover;
        _verifier = verifier;
    }

    [HttpPost("prove")]
    public async Task<IActionResult> Prove([FromBody] Groth16ProveRequest req)
    {
        try
        {
            if (req.Value < 0 || req.Threshold < 0 || req.Value >= 65536 || req.Threshold >= 65536)
                return BadRequest("Value and Threshold must be in [0, 65535].");

            if (req.Value >= req.Threshold)
                return BadRequest("Value must be less than Threshold to generate a valid proof.");

            var result = await _prover.ProveAsync(req.Value, req.Threshold);

            return Ok(new Groth16ProveResponse(
                result.Proof,
                result.PublicSignals,
                req.Threshold
            ));
        }
        catch (Exception ex)
        {
            return Problem(ex.Message);
        }
    }

    [HttpPost("verify")]
    public async Task<IActionResult> Verify([FromBody] Groth16VerifyRequest req)
    {
        try
        {
            var isValid = await _verifier.VerifyAsync(req.Proof, req.PublicSignals);

            var message = isValid
                ? "Groth16 proof verified successfully."
                : "Groth16 proof verification failed.";

            return Ok(new Groth16VerifyResponse(isValid, message, req.Threshold));
        }
        catch (Exception ex)
        {
            return Ok(new Groth16VerifyResponse(false, $"Verification error: {ex.Message}", req.Threshold));
        }
    }
}
