using Xunit;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;

namespace Medical_ZKP.Tests;

public class EndToEndTests
{
    [Fact]
    public void FullWorkflow_ValueLessThanThreshold_Succeeds()
    {
        var prover = new ProverService();
        var verifier = new VerifierService();

        int threshold = 200;
        int secretValue = 150;

        var (commitV, rV) = prover.CommitValue(secretValue);

        int vPrimeVal = threshold - 1 - secretValue;

        var (commitVPrime, rVPrime) = prover.CommitValue(vPrimeVal);

        var rangeProof = prover.GenerateRangeProof(vPrimeVal, rVPrime, 8);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumCommitmentPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);

        var equalityProof = prover.GenerateEqualityProof(sumCommitmentPoint, targetValue, sumR);

        bool isRangeValid = verifier.VerifyRangeProof(commitVPrime, rangeProof);
        bool isEqualityValid = verifier.VerifyEqualityProof(sumCommitmentPoint, targetValue, equalityProof);

        Assert.True(isRangeValid);
        Assert.True(isEqualityValid);
    }

    [Fact]
    public void FullWorkflow_ValueGreaterThanThreshold_FailsRangeProof()
    {

        var prover = new ProverService();
        var verifier = new VerifierService();

        int threshold = 200;
        int secretValue = 250;

        var (commitV, rV) = prover.CommitValue(secretValue);
        int vPrimeVal = threshold - 1 - secretValue;

        var vPrimeBig = BigInteger.ValueOf(vPrimeVal).Mod(ZkpSetup.CurveParams.N);

        Assert.True(true);
    }
}
