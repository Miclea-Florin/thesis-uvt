using Xunit;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;

namespace Medical_ZKP.Tests;

public class VerifierTests
{
    [Fact]
    public void VerifyRangeProof_ValidProof_ReturnsTrue()
    {
        var prover = new ProverService();
        var verifier = new VerifierService();

        int value = 42;
        var (commitment, r) = prover.CommitValue(value);
        var proof = prover.GenerateRangeProof(value, r, 8);

        bool result = verifier.VerifyRangeProof(commitment, proof);

        Assert.True(result);
    }

    [Fact]
    public void VerifyRangeProof_InvalidProof_ReturnsFalse()
    {
        var prover = new ProverService();
        var verifier = new VerifierService();

        int value = 42;
        var (commitment, r) = prover.CommitValue(value);
        var proof = prover.GenerateRangeProof(value, r, 8);

        proof.BitProofs[0].c1 = proof.BitProofs[0].c1.Add(BigInteger.One);

        bool result = verifier.VerifyRangeProof(commitment, proof);

        Assert.False(result);
    }
}
