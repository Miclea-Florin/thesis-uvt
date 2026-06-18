using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Commitment = Medical_ZKP.Models.Commitment;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/optimised/zkp/signed")]
public class SignedZkpController : ControllerBase
{
    private readonly Medical_ZKP.Services.Optimised.ProverService _prover;
    private readonly Medical_ZKP.Services.Optimised.VerifierService _verifier;
    private readonly IssuerService _issuer;
    private readonly AuthorityRegistry _registry;

    public SignedZkpController(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        IssuerService issuer,
        AuthorityRegistry registry)
    {
        _prover = prover;
        _verifier = verifier;
        _issuer = issuer;
        _registry = registry;
    }

    [HttpPost("issue")]
    public IActionResult Issue([FromBody] IssueRequest req)
    {
        try
        {
            var (record, value, r) = _issuer.Issue(req.Value, req.Metric, req.DocumentHash);
            return Ok(new IssueResponse(record, new HolderOpening(value, ApiMapper.ToWire(r))));
        }
        catch (Exception ex)
        {
            return Problem(ex.Message);
        }
    }

    [HttpPost("prove")]
    public IActionResult Prove([FromBody] BoundProveRequest req)
    {
        try
        {

            if (!IssuerService.VerifyRecord(req.Record))
                return BadRequest("Issuer signature on the measurement record is invalid.");

            var r = ApiMapper.FromWireBigInt(req.BlindingB64);
            var commitV = ECAlgorithms.SumOfTwoMultiplies(
                ZkpSetup.G, BigInteger.ValueOf(req.Value), ZkpSetup.H, r).Normalize();
            var recordC = ApiMapper.FromWirePoint(req.Record.CommitmentC).Normalize();
            if (!commitV.Equals(recordC))
                return BadRequest("Opening does not match the signed commitment.");

            if (req.Value >= req.Threshold)
                return BadRequest("Value must be less than Threshold to generate a valid proof.");

            var nonce = string.IsNullOrEmpty(req.NonceB64) ? null : Convert.FromBase64String(req.NonceB64);
            var context = BindingContext.Compute(req.Record, nonce);

            int vPrimeVal = req.Threshold - 1 - req.Value;
            var (commitVPrime, rVPrime) = _prover.CommitValue(vPrimeVal);
            var rangeProof = _prover.GenerateRangeProof(vPrimeVal, rVPrime, bits: 8, context: context);

            var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(req.Threshold - 1));
            var sumCommitmentPoint = commitV.Add(commitVPrime.Point).Normalize();
            var sumR = r.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var equalityProof = _prover.GenerateEqualityProof(sumCommitmentPoint, targetValue, sumR, context);

            var proofDto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, equalityProof);
            return Ok(new BoundProveResponse(
                req.Record,
                ApiMapper.ToWire(commitVPrime.Point),
                proofDto,
                req.Threshold,
                req.NonceB64));
        }
        catch (Exception ex)
        {
            return Problem(ex.Message);
        }
    }

    [HttpPost("verify")]
    public IActionResult Verify([FromBody] BoundVerifyRequest req)
    {
        try
        {

            var check = _registry.CheckRecord(req.Record);
            if (check != AuthorityCheck.Ok)
                return Ok(new VerifyResponse(
                    false,
                    check == AuthorityCheck.UntrustedAuthority
                        ? "Rejected: issuer is not a whitelisted authority."
                        : "Issuer signature on the record is invalid.",
                    req.Threshold));

            var nonce = string.IsNullOrEmpty(req.NonceB64) ? null : Convert.FromBase64String(req.NonceB64);
            var context = BindingContext.Compute(req.Record, nonce);

            var commitVPoint = ApiMapper.FromWirePoint(req.Record.CommitmentC);
            var commitVPrimePoint = ApiMapper.FromWirePoint(req.CommitmentVPrime);
            var (rangeProof, equalityProof) = Medical_ZKP.Models.Optimised.ApiMapper.FromDto(req.Proof);
            var commitVPrime = new Commitment(commitVPrimePoint);

            if (!_verifier.VerifyRangeProof(commitVPrime, rangeProof, context))
                return Ok(new VerifyResponse(false, "Range proof failed (or not bound to this signature).", req.Threshold));

            var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(req.Threshold - 1));
            var sumCommitmentPoint = commitVPoint.Add(commitVPrimePoint).Normalize();
            if (!_verifier.VerifyEqualityProof(sumCommitmentPoint, targetValue, equalityProof, context))
                return Ok(new VerifyResponse(false, "Equality proof failed (or not bound to this signature).", req.Threshold));

            return Ok(new VerifyResponse(
                true,
                $"Verified: issuer '{req.Record.IssuerId}' signed metric '{req.Record.Metric}' and its value is below {req.Threshold}.",
                req.Threshold));
        }
        catch (Exception ex)
        {
            return Ok(new VerifyResponse(false, $"Verification error: {ex.Message}", req.Threshold));
        }
    }
}
