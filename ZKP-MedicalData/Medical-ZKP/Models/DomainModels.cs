using Org.BouncyCastle.Math.EC;

namespace Medical_ZKP.Models;

public class MedicalValue
{
    public int Value { get; set; }
    public string Metric { get; set; } = string.Empty;

    public MedicalValue(int value, string metric)
    {
        Value = value;
        Metric = metric;
    }
}

public class Commitment
{
    public ECPoint Point { get; set; }

    public Commitment(ECPoint point)
    {
        Point = point;
    }

    public override string ToString()
    {
        return Convert.ToHexString(Point.GetEncoded(true));
    }
}

public class ZkpProof
{
    public List<Commitment> BitCommitments { get; set; } = new();
    public List<SigmaOrProof> BitProofs { get; set; } = new();
    public SchnorrProof SumCheckProof { get; set; } = new();
}

public class SigmaOrProof
{
    public ECPoint A1 { get; set; } = null!;
    public ECPoint A2 { get; set; } = null!;
    public Org.BouncyCastle.Math.BigInteger c1 { get; set; } = null!;
    public Org.BouncyCastle.Math.BigInteger c2 { get; set; } = null!;
    public Org.BouncyCastle.Math.BigInteger z1 { get; set; } = null!;
    public Org.BouncyCastle.Math.BigInteger z2 { get; set; } = null!;
}

public class SchnorrProof
{
    public ECPoint R { get; set; } = null!;
    public Org.BouncyCastle.Math.BigInteger S { get; set; } = null!;
}
