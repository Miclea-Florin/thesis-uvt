using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Org.BouncyCastle.Math.EC.Multiplier;
using Org.BouncyCastle.Security;
using System.Text;

namespace Medical_ZKP.Services;

public static class ZkpSetup
{
    public static readonly X9ECParameters CurveParams = SecNamedCurves.GetByName("secp256k1");
    public static readonly ECDomainParameters DomainParams = new ECDomainParameters(CurveParams.Curve, CurveParams.G, CurveParams.N, CurveParams.H);
    public static readonly ECPoint G = CurveParams.G;
    public static readonly ECPoint H;

    public const int SmallMultiplesOfGCount = 16;
    public static readonly ECPoint[] SmallMultiplesOfG = new ECPoint[SmallMultiplesOfGCount];

    private static readonly SecureRandom SecureRandom = new SecureRandom();
    private static readonly BigInteger FieldPrime = CurveParams.Curve.Field.Characteristic;
    private static readonly BigInteger SqrtExponent = FieldPrime.Add(BigInteger.One).ShiftRight(2);
    private static readonly byte[] HSeed = Encoding.UTF8.GetBytes("Medical-ZKP/H-generator/v1");

    static ZkpSetup()
    {
        H = GenerateH();

        if (H.IsInfinity)
            throw new InvalidOperationException("Generated H is point at infinity.");
        if (H.Equals(G))
            throw new InvalidOperationException("Generated H must differ from G.");
        if (!H.Multiply(CurveParams.N).IsInfinity)
            throw new InvalidOperationException("Generated H is not in the prime-order subgroup.");

        FixedPointUtilities.Precompute(G);
        FixedPointUtilities.Precompute(H);

        SmallMultiplesOfG[0] = CurveParams.Curve.Infinity;
        if (SmallMultiplesOfGCount > 1)
            SmallMultiplesOfG[1] = G.Normalize();
        for (int j = 2; j < SmallMultiplesOfGCount; j++)
            SmallMultiplesOfG[j] = SmallMultiplesOfG[j - 1].Add(G).Normalize();
    }

    private static ECPoint GenerateH()
    {

        for (var counter = 0; ; counter++)
        {
            var candidate = TryMapCounterToPoint(counter);
            if (candidate is null)
            {
                continue;
            }

            var point = candidate.Normalize();
            if (!point.IsInfinity && !point.Equals(G))
                return point;
        }
    }

    private static ECPoint? TryMapCounterToPoint(int counter)
    {
        Span<byte> counterBytes = stackalloc byte[4];
        counterBytes[0] = (byte)((counter >> 24) & 0xFF);
        counterBytes[1] = (byte)((counter >> 16) & 0xFF);
        counterBytes[2] = (byte)((counter >> 8) & 0xFF);
        counterBytes[3] = (byte)(counter & 0xFF);

        var input = new byte[HSeed.Length + counterBytes.Length];
        Buffer.BlockCopy(HSeed, 0, input, 0, HSeed.Length);
        counterBytes.CopyTo(input.AsSpan(HSeed.Length));

        var digest = System.Security.Cryptography.SHA256.HashData(input);
        var x = new BigInteger(1, digest).Mod(FieldPrime);

        var rhs = x.ModPow(BigInteger.Three, FieldPrime)
            .Add(CurveParams.Curve.B.ToBigInteger())
            .Mod(FieldPrime);

        var legendre = rhs.ModPow(FieldPrime.Subtract(BigInteger.One).ShiftRight(1), FieldPrime);
        if (!legendre.Equals(BigInteger.One))
            return null;

        var y = rhs.ModPow(SqrtExponent, FieldPrime);

        if (y.TestBit(0))
            y = FieldPrime.Subtract(y);

        return CurveParams.Curve.CreatePoint(x, y);
    }

    public static BigInteger GetRandomScalar()
    {

        var n = CurveParams.N;
        var bitLength = n.BitLength;

        while (true)
        {
            var k = new BigInteger(bitLength, SecureRandom);
            if (k.CompareTo(BigInteger.One) >= 0 && k.CompareTo(n) < 0)
                return k;
        }
    }
}
