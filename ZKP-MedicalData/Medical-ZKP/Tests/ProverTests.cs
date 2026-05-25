using Xunit;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;

namespace Medical_ZKP.Tests;

public class ProverTests
{
    [Fact]
    public void CommitValue_ReturnsValidCommitment()
    {
        var prover = new ProverService();
        var (commitment, r) = prover.CommitValue(100);

        Assert.NotNull(commitment);
        Assert.NotNull(commitment.Point);
        Assert.NotNull(r);

        var expected = ZkpSetup.G.Multiply(BigInteger.ValueOf(100)).Add(ZkpSetup.H.Multiply(r)).Normalize();
        Assert.Equal(expected, commitment.Point.Normalize());
    }

    [Fact]
    public void GenerateRangeProof_ReturnsProofStructure()
    {
        var prover = new ProverService();
        var (commitment, r) = prover.CommitValue(50);

        var proof = prover.GenerateRangeProof(50, r, 8);

        Assert.NotNull(proof);
        Assert.Equal(8, proof.BitCommitments.Count);
        Assert.Equal(8, proof.BitProofs.Count);
        Assert.NotNull(proof.SumCheckProof);
    }
}
