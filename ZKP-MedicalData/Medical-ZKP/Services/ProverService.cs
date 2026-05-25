using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Org.BouncyCastle.Security;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public class ProverService
{
    private readonly SecureRandom _random = new SecureRandom();

    public (Commitment commitment, BigInteger r) CommitValue(int value)
    {
        var v = BigInteger.ValueOf(value);
        var r = ZkpSetup.GetRandomScalar();

        var C = ZkpSetup.G.Multiply(v).Add(ZkpSetup.H.Multiply(r)).Normalize();

        return (new Commitment(C), r);
    }

    public ZkpProof GenerateRangeProof(int value, BigInteger r, int bits = 8)
    {
        if (bits <= 0)
            throw new ArgumentOutOfRangeException(nameof(bits), "bits must be positive.");

        var bitValues = new int[bits];
        var tempVal = value;
        for (int i = 0; i < bits; i++)
        {
            bitValues[i] = tempVal & 1;
            tempVal >>= 1;
        }

        var bitRs = new BigInteger[bits];
        var bitCs = new ECPoint[bits];
        var bitProofs = new SigmaOrProof[bits];

        var n = ZkpSetup.CurveParams.N;
        BigInteger sumR = BigInteger.Zero;

        for (int i = 0; i < bits; i++)
        {
            bitRs[i] = ZkpSetup.GetRandomScalar();
            var bVal = BigInteger.ValueOf(bitValues[i]);

            bitCs[i] = ZkpSetup.G.Multiply(bVal).Add(ZkpSetup.H.Multiply(bitRs[i]));

            sumR = sumR.Add(bitRs[i].ShiftLeft(i)).Mod(n);

            bitProofs[i] = GenerateOrProof(bitValues[i], bitRs[i], bitCs[i]);
        }

        ECPoint sumC = bitCs[bits - 1];
        for (int i = bits - 2; i >= 0; i--)
        {
            sumC = sumC.Twice().Add(bitCs[i]);
        }

        var vBig = BigInteger.ValueOf(value);
        var C = ZkpSetup.G.Multiply(vBig).Add(ZkpSetup.H.Multiply(r));

        var delta = C.Subtract(sumC).Normalize();
        var deltaR = r.Subtract(sumR).Mod(n);

        var equalityProof = GenerateSchnorrProof(delta, ZkpSetup.H, deltaR);

        return new ZkpProof
        {
            BitCommitments = bitCs.Select(p => new Commitment(p.Normalize())).ToList(),
            BitProofs = bitProofs.ToList(),
            SumCheckProof = equalityProof
        };
    }

    private SigmaOrProof GenerateOrProof(int bit, BigInteger r, ECPoint C)
    {

        var w = r;
        var q = ZkpSetup.CurveParams.N;

        var u = ZkpSetup.GetRandomScalar();

        BigInteger c1, c2, z1, z2;
        ECPoint A1, A2;

        if (bit == 0)
        {

            c2 = ZkpSetup.GetRandomScalar();
            z2 = ZkpSetup.GetRandomScalar();

            var C_minus_G = C.Subtract(ZkpSetup.G);
            A2 = ZkpSetup.H.Multiply(z2).Subtract(C_minus_G.Multiply(c2));

            A1 = ZkpSetup.H.Multiply(u);

            var c = HashPoints(A1, A2, C);

            c1 = c.Subtract(c2).Mod(q);

            z1 = u.Add(c1.Multiply(w)).Mod(q);
        }
        else
        {

            c1 = ZkpSetup.GetRandomScalar();
            z1 = ZkpSetup.GetRandomScalar();

            A1 = ZkpSetup.H.Multiply(z1).Subtract(C.Multiply(c1));

            A2 = ZkpSetup.H.Multiply(u);

            var c = HashPoints(A1, A2, C);

            c2 = c.Subtract(c1).Mod(q);

            z2 = u.Add(c2.Multiply(w)).Mod(q);
        }

        return new SigmaOrProof
        {
            A1 = A1, A2 = A2,
            c1 = c1, c2 = c2,
            z1 = z1, z2 = z2
        };
    }

    private SchnorrProof GenerateSchnorrProof(ECPoint P, ECPoint Generator, BigInteger scalar)
    {

        var k = ZkpSetup.GetRandomScalar();
        var R = Generator.Multiply(k).Normalize();

        var e = HashPoints(P, R, Generator);

        var s = k.Add(e.Multiply(scalar)).Mod(ZkpSetup.CurveParams.N);

        return new SchnorrProof { R = R, S = s };
    }

    public SchnorrProof GenerateEqualityProof(ECPoint C, ECPoint TargetValue, BigInteger r)
    {

        var delta = C.Subtract(TargetValue).Normalize();
        return GenerateSchnorrProof(delta, ZkpSetup.H, r);
    }

    private BigInteger HashPoints(params ECPoint[] points)
    {

        var ms = new MemoryStream();
        foreach (var p in points)
        {
            var encoded = p.GetEncoded(true);
            ms.Write(encoded);
        }
        var digest = System.Security.Cryptography.SHA256.HashData(ms.ToArray());
        return new BigInteger(1, digest).Mod(ZkpSetup.CurveParams.N);
    }
}
