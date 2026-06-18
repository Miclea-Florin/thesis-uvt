using Medical_ZKP.Models.Optimised;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Org.BouncyCastle.Security;
using Commitment = Medical_ZKP.Models.Commitment;
using SchnorrProof = Medical_ZKP.Models.SchnorrProof;
using BitOps = System.Numerics.BitOperations;

namespace Medical_ZKP.Services.Optimised;

public class ProverService
{
    private static readonly byte[] DstSumCheck = System.Text.Encoding.UTF8.GetBytes("Medical-ZKP/Optimised/v2/SumCheck");
    private static readonly byte[] DstEquality = System.Text.Encoding.UTF8.GetBytes("Medical-ZKP/Optimised/v2/Equality");

    public const int DefaultBase = 4;

    private readonly SecureRandom _random = new SecureRandom();

    public (Commitment commitment, BigInteger r) CommitValue(int value)
    {
        var v = BigInteger.ValueOf(value);
        var r = ZkpSetup.GetRandomScalar();

        var C = ECAlgorithms.SumOfTwoMultiplies(ZkpSetup.G, v, ZkpSetup.H, r).Normalize();
        return (new Commitment(C), r);
    }

    public ZkpProof GenerateRangeProof(int value, BigInteger r, int bits = 8, int baseB = DefaultBase, byte[]? context = null)
    {
        if (bits <= 0)
            throw new ArgumentOutOfRangeException(nameof(bits), "bits must be positive.");
        if (baseB < 2 || (baseB & (baseB - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(baseB), "baseB must be a power of 2 ≥ 2.");
        if (baseB > ZkpSetup.SmallMultiplesOfGCount)
            throw new ArgumentOutOfRangeException(nameof(baseB),
                $"baseB exceeds ZkpSetup.SmallMultiplesOfGCount ({ZkpSetup.SmallMultiplesOfGCount}).");

        int logB = BitOps.Log2((uint)baseB);
        int digits = (bits + logB - 1) / logB;

        var digitValues = new int[digits];
        var tempVal = value;
        int mask = baseB - 1;
        for (int i = 0; i < digits; i++)
        {
            digitValues[i] = tempVal & mask;
            tempVal >>= logB;
        }

        var digitRs = new BigInteger[digits];
        var digitCs = new ECPoint[digits];
        var digitProofs = new SigmaOrProof[digits];

        var n = ZkpSetup.CurveParams.N;
        BigInteger sumR = BigInteger.Zero;
        var baseBig = BigInteger.ValueOf(baseB);

        for (int i = 0; i < digits; i++)
        {
            digitRs[i] = ZkpSetup.GetRandomScalar();
            var dVal = BigInteger.ValueOf(digitValues[i]);

            digitCs[i] = ECAlgorithms.SumOfTwoMultiplies(ZkpSetup.G, dVal, ZkpSetup.H, digitRs[i]);
            sumR = sumR.Add(digitRs[i].Multiply(baseBig.Pow(i))).Mod(n);

            digitProofs[i] = GenerateOrProof(digitValues[i], digitRs[i], digitCs[i], baseB, context);
        }

        return FinaliseRangeProof(value, r, baseB, logB, digitRs, digitCs, digitProofs, sumR, baseBig, n, context);
    }

    public ZkpProof GenerateRangeProofParallel(
        int value, BigInteger r, int bits = 8, int baseB = DefaultBase, int maxDegreeOfParallelism = -1, byte[]? context = null)
    {
        if (bits <= 0)
            throw new ArgumentOutOfRangeException(nameof(bits), "bits must be positive.");
        if (baseB < 2 || (baseB & (baseB - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(baseB), "baseB must be a power of 2 ≥ 2.");
        if (baseB > ZkpSetup.SmallMultiplesOfGCount)
            throw new ArgumentOutOfRangeException(nameof(baseB),
                $"baseB exceeds ZkpSetup.SmallMultiplesOfGCount ({ZkpSetup.SmallMultiplesOfGCount}).");

        int logB = BitOps.Log2((uint)baseB);
        int digits = (bits + logB - 1) / logB;

        var digitValues = new int[digits];
        var tempVal = value;
        int mask = baseB - 1;
        for (int i = 0; i < digits; i++)
        {
            digitValues[i] = tempVal & mask;
            tempVal >>= logB;
        }

        var digitRs = new BigInteger[digits];
        var orUs    = new BigInteger[digits];
        var orCSim  = new BigInteger[digits][];
        var orZSim  = new BigInteger[digits][];

        for (int i = 0; i < digits; i++)
        {
            digitRs[i] = ZkpSetup.GetRandomScalar();
            orUs[i]    = ZkpSetup.GetRandomScalar();
            orCSim[i]  = new BigInteger[baseB];
            orZSim[i]  = new BigInteger[baseB];
            for (int j = 0; j < baseB; j++)
            {
                if (j == digitValues[i]) continue;
                orCSim[i][j] = ZkpSetup.GetRandomScalar();
                orZSim[i][j] = ZkpSetup.GetRandomScalar();
            }
        }

        var digitCs = new ECPoint[digits];
        var digitProofs = new SigmaOrProof[digits];

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism > 0
                ? maxDegreeOfParallelism
                : Environment.ProcessorCount
        };

        Parallel.For(0, digits, options, i =>
        {
            var dVal = BigInteger.ValueOf(digitValues[i]);
            digitCs[i] = ECAlgorithms.SumOfTwoMultiplies(
                ZkpSetup.G, dVal, ZkpSetup.H, digitRs[i]);

            digitProofs[i] = GenerateOrProofPreRandomised(
                digitValues[i], digitRs[i], digitCs[i], baseB,
                orUs[i], orCSim[i], orZSim[i], context);
        });

        var n = ZkpSetup.CurveParams.N;
        var baseBig = BigInteger.ValueOf(baseB);
        BigInteger sumR = BigInteger.Zero;
        for (int i = 0; i < digits; i++)
            sumR = sumR.Add(digitRs[i].Multiply(baseBig.Pow(i))).Mod(n);

        return FinaliseRangeProof(value, r, baseB, logB, digitRs, digitCs, digitProofs, sumR, baseBig, n, context);
    }

    private static ZkpProof FinaliseRangeProof(
        int value, BigInteger r, int baseB, int logB,
        BigInteger[] digitRs, ECPoint[] digitCs, SigmaOrProof[] digitProofs,
        BigInteger sumR, BigInteger baseBig, BigInteger n, byte[]? context)
    {
        int digits = digitCs.Length;

        ECPoint sumC = digitCs[digits - 1];
        for (int i = digits - 2; i >= 0; i--)
        {
            for (int k = 0; k < logB; k++)
                sumC = sumC.Twice();
            sumC = sumC.Add(digitCs[i]);
        }

        var vBig = BigInteger.ValueOf(value);

        var C = ECAlgorithms.SumOfTwoMultiplies(ZkpSetup.G, vBig, ZkpSetup.H, r);

        var delta = C.Subtract(sumC).Normalize();
        var deltaR = r.Subtract(sumR).Mod(n);

        var kNonce = ZkpSetup.GetRandomScalar();
        var R = ZkpSetup.H.Multiply(kNonce).Normalize();
        var e = HashPointsWithDst(DstSumCheck, context, delta, R, ZkpSetup.H);
        var s = kNonce.Add(e.Multiply(deltaR)).Mod(n);
        var equalityProof = new SchnorrProof { R = R, S = s };

        return new ZkpProof
        {
            BitCommitments = digitCs.Select(p => new Commitment(p.Normalize())).ToList(),
            BitProofs = digitProofs.ToList(),
            SumCheckProof = equalityProof
        };
    }

    private SigmaOrProof GenerateOrProof(int realIndex, BigInteger r, ECPoint C, int baseB, byte[]? context)
    {

        var u = ZkpSetup.GetRandomScalar();
        var cSim = new BigInteger[baseB];
        var zSim = new BigInteger[baseB];
        for (int j = 0; j < baseB; j++)
        {
            if (j == realIndex) continue;
            cSim[j] = ZkpSetup.GetRandomScalar();
            zSim[j] = ZkpSetup.GetRandomScalar();
        }
        return GenerateOrProofPreRandomised(realIndex, r, C, baseB, u, cSim, zSim, context);
    }

    internal static SigmaOrProof GenerateOrProofPreRandomised(
        int realIndex, BigInteger r, ECPoint C, int baseB,
        BigInteger u, BigInteger[] cSim, BigInteger[] zSim, byte[]? context)
    {
        var q = ZkpSetup.CurveParams.N;

        var c = new BigInteger[baseB];
        var z = new BigInteger[baseB];
        var A = new ECPoint[baseB];

        for (int j = 0; j < baseB; j++)
        {
            if (j == realIndex) continue;

            c[j] = cSim[j];
            z[j] = zSim[j];

            ECPoint target_j = (j == 0)
                ? C
                : C.Subtract(ZkpSetup.SmallMultiplesOfG[j]);

            var negCj = q.Subtract(c[j]);
            A[j] = ECAlgorithms.SumOfTwoMultiplies(
                ZkpSetup.H, z[j],
                target_j,   negCj);
        }

        A[realIndex] = ZkpSetup.H.Multiply(u);

        var hashInput = new ECPoint[baseB + 1];
        Array.Copy(A, hashInput, baseB);
        hashInput[baseB] = C;
        var cTotal = HashPointsWithDst(DstForOrBase(baseB), context, hashInput);

        var cSum = BigInteger.Zero;
        for (int j = 0; j < baseB; j++)
        {
            if (j == realIndex) continue;
            cSum = cSum.Add(c[j]).Mod(q);
        }
        c[realIndex] = cTotal.Subtract(cSum).Mod(q);
        z[realIndex] = u.Add(c[realIndex].Multiply(r)).Mod(q);

        return new SigmaOrProof { c = c, z = z };
    }

    private SchnorrProof GenerateSchnorrProof(ECPoint P, ECPoint Generator, BigInteger scalar, byte[] dst, byte[]? context)
    {
        var k = ZkpSetup.GetRandomScalar();
        var R = Generator.Multiply(k).Normalize();

        var e = HashPointsWithDst(dst, context, P, R, Generator);
        var s = k.Add(e.Multiply(scalar)).Mod(ZkpSetup.CurveParams.N);

        return new SchnorrProof { R = R, S = s };
    }

    public SchnorrProof GenerateEqualityProof(ECPoint C, ECPoint TargetValue, BigInteger r, byte[]? context = null)
    {
        var delta = C.Subtract(TargetValue).Normalize();
        return GenerateSchnorrProof(delta, ZkpSetup.H, r, DstEquality, context);
    }

    internal static byte[] DstForOrBase(int baseB) =>
        System.Text.Encoding.UTF8.GetBytes($"Medical-ZKP/Optimised/v4/OR/B={baseB}");

    private static BigInteger HashPointsWithDst(byte[] dst, byte[]? context, params ECPoint[] points)
    {
        var ms = new MemoryStream();
        ms.WriteByte((byte)dst.Length);
        ms.Write(dst, 0, dst.Length);

        if (context is { Length: > 0 })
        {
            ms.WriteByte((byte)context.Length);
            ms.Write(context, 0, context.Length);
        }
        foreach (var p in points)
        {
            var encoded = p.GetEncoded(true);
            ms.Write(encoded);
        }
        var digest = System.Security.Cryptography.SHA256.HashData(ms.ToArray());
        return new BigInteger(1, digest).Mod(ZkpSetup.CurveParams.N);
    }
}
