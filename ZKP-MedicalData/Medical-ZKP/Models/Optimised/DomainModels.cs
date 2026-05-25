using Medical_ZKP.Models;
using Org.BouncyCastle.Math.EC;

namespace Medical_ZKP.Models.Optimised;

public class SigmaOrProof
{
    public Org.BouncyCastle.Math.BigInteger[] c { get; set; } = Array.Empty<Org.BouncyCastle.Math.BigInteger>();
    public Org.BouncyCastle.Math.BigInteger[] z { get; set; } = Array.Empty<Org.BouncyCastle.Math.BigInteger>();
}

public class ZkpProof
{
    public List<Commitment> BitCommitments { get; set; } = new();
    public List<SigmaOrProof> BitProofs { get; set; } = new();
    public SchnorrProof SumCheckProof { get; set; } = new();
}
