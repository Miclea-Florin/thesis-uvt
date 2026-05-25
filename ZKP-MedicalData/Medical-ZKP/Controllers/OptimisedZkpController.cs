using Medical_ZKP.Models.Optimised;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Math;
using Commitment = Medical_ZKP.Models.Commitment;
using ProveRequest = Medical_ZKP.Models.ProveRequest;
using VerifyResponse = Medical_ZKP.Models.VerifyResponse;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/optimised/zkp")]
public class OptimisedZkpController : ControllerBase
{
    private readonly Medical_ZKP.Services.Optimised.ProverService _prover;
    private readonly Medical_ZKP.Services.Optimised.VerifierService _verifier;

    public OptimisedZkpController(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier)
    {
        _prover = prover;
        _verifier = verifier;
    }

    [HttpPost("prove")]
    public IActionResult Prove([FromBody] ProveRequest req)
    {
        try
        {
            if (req.Value >= req.Threshold)
                return BadRequest("Value must be less than Threshold to generate a valid proof.");

            var (commitV, rV) = _prover.CommitValue(req.Value);
            int vPrimeVal = req.Threshold - 1 - req.Value;
            var (commitVPrime, rVPrime) = _prover.CommitValue(vPrimeVal);

            var rangeProof = _prover.GenerateRangeProof(vPrimeVal, rVPrime, bits: 8);

            var targetValue = Medical_ZKP.Services.ZkpSetup.G.Multiply(
                BigInteger.ValueOf(req.Threshold - 1));
            var sumCommitmentPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(Medical_ZKP.Services.ZkpSetup.CurveParams.N);

            var equalityProof = _prover.GenerateEqualityProof(
                sumCommitmentPoint, targetValue, sumR);

            var response = new ProveResponseOptimised(
                commitV.Point.ToWire(),
                commitVPrime.Point.ToWire(),
                rangeProof.ToDto(equalityProof),
                req.Threshold
            );

            return Ok(response);
        }
        catch (Exception ex)
        {
            return Problem(ex.Message);
        }
    }

    [HttpPost("verify")]
    public IActionResult Verify([FromBody] VerifyRequestOptimised req)
    {
        try
        {
            var commitVPoint = ApiMapper.FromWirePoint(req.CommitmentV);
            var commitVPrimePoint = ApiMapper.FromWirePoint(req.CommitmentVPrime);
            var (rangeProof, equalityProof) = req.Proof.FromDto();

            var commitVPrime = new Commitment(commitVPrimePoint);

            bool isRangeValid = _verifier.VerifyRangeProof(commitVPrime, rangeProof);
            if (!isRangeValid)
                return Ok(new VerifyResponse(false, "Range proof failed.", req.Threshold));

            var targetValue = Medical_ZKP.Services.ZkpSetup.G.Multiply(
                BigInteger.ValueOf(req.Threshold - 1));
            var sumCommitmentPoint = commitVPoint.Add(commitVPrimePoint).Normalize();

            bool isEqualityValid = _verifier.VerifyEqualityProof(
                sumCommitmentPoint, targetValue, equalityProof);
            if (!isEqualityValid)
                return Ok(new VerifyResponse(false, "Equality proof failed.", req.Threshold));

            return Ok(new VerifyResponse(true, "Proof verified successfully.", req.Threshold));
        }
        catch (Exception ex)
        {
            return Ok(new VerifyResponse(false, $"Verification error: {ex.Message}", req.Threshold));
        }
    }
}
