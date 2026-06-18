using Medical_ZKP.Models.Optimised;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Org.BouncyCastle.Security;
using Commitment = Medical_ZKP.Models.Commitment;
using SchnorrProof = Medical_ZKP.Models.SchnorrProof;
using BitOps = System.Numerics.BitOperations;

namespace Medical_ZKP.Services.Optimised;

public class VerifierService
{
    private static readonly byte[] DstSumCheck = System.Text.Encoding.UTF8.GetBytes("Medical-ZKP/Optimised/v2/SumCheck");
    private static readonly byte[] DstEquality = System.Text.Encoding.UTF8.GetBytes("Medical-ZKP/Optimised/v2/Equality");

    private readonly SecureRandom _random = new SecureRandom();

    public bool VerifyRangeProof(Commitment commitment, ZkpProof proof, byte[]? context = null)
    {
        try
        {
            var digits = proof.BitCommitments.Count;
            if (digits == 0)
            {
                Console.WriteLine("Range proof has no digit commitments.");
                return false;
            }

            var baseB = proof.BitProofs[0].c.Length;
            if (baseB < 2 || (baseB & (baseB - 1)) != 0)
            {
                Console.WriteLine($"Invalid OR-proof base {baseB}.");
                return false;
            }
            int logB = BitOps.Log2((uint)baseB);

            for (int i = 0; i < digits; i++)
            {
                var Ci = proof.BitCommitments[i].Point;
                var orProof = proof.BitProofs[i];
                if (orProof.c.Length != baseB || orProof.z.Length != baseB)
                {
                    Console.WriteLine($"OR proof {i} has inconsistent base.");
                    return false;
                }

                if (!VerifyOrProof(Ci, orProof, baseB, context))
                {
                    Console.WriteLine($"OR proof {i} failed.");
                    return false;
                }
            }

            ECPoint sumC = proof.BitCommitments[digits - 1].Point;
            for (int i = digits - 2; i >= 0; i--)
            {
                for (int k = 0; k < logB; k++)
                    sumC = sumC.Twice();
                sumC = sumC.Add(proof.BitCommitments[i].Point);
            }

            var delta = commitment.Point.Subtract(sumC).Normalize();
            return VerifySchnorr(DstSumCheck, delta, proof.SumCheckProof, context);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Verification error: {ex.Message}");
            return false;
        }
    }

    private bool VerifyOrProof(ECPoint C, SigmaOrProof proof, int baseB, byte[]? context)
    {

        var q = ZkpSetup.CurveParams.N;
        var A = new ECPoint[baseB];

        for (int j = 0; j < baseB; j++)
        {
            ECPoint target_j = (j == 0)
                ? C
                : C.Subtract(ZkpSetup.G.Multiply(BigInteger.ValueOf(j))).Normalize();

            var negCj = q.Subtract(proof.c[j]);
            A[j] = ECAlgorithms.SumOfTwoMultiplies(
                ZkpSetup.H, proof.z[j],
                target_j,   negCj);
        }

        var dst = ProverService.DstForOrBase(baseB);
        var hashInput = new ECPoint[baseB + 1];
        Array.Copy(A, hashInput, baseB);
        hashInput[baseB] = C;
        var cExpected = HashPointsWithDst(dst, context, hashInput);

        BigInteger cSum = BigInteger.Zero;
        for (int j = 0; j < baseB; j++)
            cSum = cSum.Add(proof.c[j]).Mod(q);

        return cSum.Equals(cExpected);
    }

    public bool VerifyEqualityProof(ECPoint C, ECPoint TargetValue, SchnorrProof proof, byte[]? context = null)
    {
        var delta = C.Subtract(TargetValue).Normalize();
        return VerifySchnorr(DstEquality, delta, proof, context);
    }

    private bool VerifySchnorr(byte[] dst, ECPoint P, SchnorrProof proof, byte[]? context)
    {
        var q = ZkpSetup.CurveParams.N;
        var e = HashPointsWithDst(dst, context, P, proof.R, ZkpSetup.H);
        var negE = q.Subtract(e);

        var R_reconstructed = ECAlgorithms.SumOfTwoMultiplies(
            ZkpSetup.H, proof.S,
            P,          negE);

        return R_reconstructed.Equals(proof.R);
    }

    public sealed class BatchItem
    {
        public required Commitment   CommitV         { get; init; }
        public required Commitment   CommitVPrime    { get; init; }
        public required ZkpProof     RangeProof      { get; init; }
        public required SchnorrProof EqualityProof   { get; init; }
        public required int          Threshold       { get; init; }
    }

    public bool VerifyAll(IReadOnlyList<BatchItem> items)
    {
        if (items.Count == 0) return true;

        var q = ZkpSetup.CurveParams.N;

        var sumCheckDeltas = new ECPoint[items.Count];
        var sumCheckEs     = new BigInteger[items.Count];
        var equalityDeltas = new ECPoint[items.Count];
        var equalityEs     = new BigInteger[items.Count];

        for (int idx = 0; idx < items.Count; idx++)
        {
            var item = items[idx];
            var proof = item.RangeProof;
            var digits = proof.BitCommitments.Count;
            if (digits == 0) return false;

            var baseB = proof.BitProofs[0].c.Length;
            if (baseB < 2 || (baseB & (baseB - 1)) != 0) return false;
            int logB = BitOps.Log2((uint)baseB);

            for (int i = 0; i < digits; i++)
            {
                if (!VerifyOrProof(proof.BitCommitments[i].Point, proof.BitProofs[i], baseB, null))
                    return false;
            }

            ECPoint sumC = proof.BitCommitments[digits - 1].Point;
            for (int i = digits - 2; i >= 0; i--)
            {
                for (int k = 0; k < logB; k++)
                    sumC = sumC.Twice();
                sumC = sumC.Add(proof.BitCommitments[i].Point);
            }

            var delta_s = item.CommitVPrime.Point.Subtract(sumC).Normalize();
            sumCheckDeltas[idx] = delta_s;
            sumCheckEs[idx] = HashPointsWithDst(
                DstSumCheck, null, delta_s, proof.SumCheckProof.R, ZkpSetup.H);

            var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(item.Threshold - 1));
            var sumCommitment = item.CommitV.Point.Add(item.CommitVPrime.Point).Normalize();
            var delta_e = sumCommitment.Subtract(targetValue).Normalize();
            equalityDeltas[idx] = delta_e;
            equalityEs[idx] = HashPointsWithDst(
                DstEquality, null, delta_e, item.EqualityProof.R, ZkpSetup.H);
        }

        var pointCount = 1 + 4 * items.Count;
        var points  = new ECPoint[pointCount];
        var scalars = new BigInteger[pointCount];

        BigInteger sCombined = BigInteger.Zero;
        int p = 1;

        for (int idx = 0; idx < items.Count; idx++)
        {
            var item = items[idx];

            var alphaSum = NextScalar();
            var alphaEq  = NextScalar();

            sCombined = sCombined.Add(alphaSum.Multiply(item.RangeProof.SumCheckProof.S)).Mod(q);
            points[p]  = item.RangeProof.SumCheckProof.R;
            scalars[p] = q.Subtract(alphaSum);
            p++;
            points[p]  = sumCheckDeltas[idx];
            scalars[p] = q.Subtract(alphaSum.Multiply(sumCheckEs[idx]).Mod(q));
            p++;

            sCombined = sCombined.Add(alphaEq.Multiply(item.EqualityProof.S)).Mod(q);
            points[p]  = item.EqualityProof.R;
            scalars[p] = q.Subtract(alphaEq);
            p++;
            points[p]  = equalityDeltas[idx];
            scalars[p] = q.Subtract(alphaEq.Multiply(equalityEs[idx]).Mod(q));
            p++;
        }

        points[0]  = ZkpSetup.H;
        scalars[0] = sCombined;

        var result = ECAlgorithms.SumOfMultiplies(points, scalars);
        return result.IsInfinity;
    }

    private BigInteger NextScalar()
    {
        var q = ZkpSetup.CurveParams.N;
        var bitLength = q.BitLength;
        while (true)
        {
            var k = new BigInteger(bitLength, _random);
            if (k.CompareTo(BigInteger.One) >= 0 && k.CompareTo(q) < 0)
                return k;
        }
    }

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

    public bool VerifyRangeProofParallel(
        Commitment commitment, ZkpProof proof, int maxDegreeOfParallelism = -1)
    {
        try
        {
            var digits = proof.BitCommitments.Count;
            if (digits == 0)
            {
                Console.WriteLine("Range proof has no digit commitments.");
                return false;
            }

            var baseB = proof.BitProofs[0].c.Length;
            if (baseB < 2 || (baseB & (baseB - 1)) != 0)
            {
                Console.WriteLine($"Invalid OR-proof base {baseB}.");
                return false;
            }
            int logB = BitOps.Log2((uint)baseB);

            for (int i = 0; i < digits; i++)
            {
                var op = proof.BitProofs[i];
                if (op.c.Length != baseB || op.z.Length != baseB)
                {
                    Console.WriteLine($"OR proof {i} has inconsistent base.");
                    return false;
                }
            }

            bool allOk = true;
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = maxDegreeOfParallelism > 0
                    ? maxDegreeOfParallelism
                    : Environment.ProcessorCount
            };
            Parallel.For(0, digits, options, (i, state) =>
            {
                if (state.ShouldExitCurrentIteration) return;
                if (!VerifyOrProof(proof.BitCommitments[i].Point, proof.BitProofs[i], baseB, null))
                {

                    System.Threading.Volatile.Write(ref allOk, false);
                    state.Stop();
                }
            });
            if (!allOk) return false;

            ECPoint sumC = proof.BitCommitments[digits - 1].Point;
            for (int i = digits - 2; i >= 0; i--)
            {
                for (int k = 0; k < logB; k++)
                    sumC = sumC.Twice();
                sumC = sumC.Add(proof.BitCommitments[i].Point);
            }

            var delta = commitment.Point.Subtract(sumC).Normalize();
            return VerifySchnorr(DstSumCheck, delta, proof.SumCheckProof, null);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Verification error: {ex.Message}");
            return false;
        }
    }

    public bool VerifyAllParallel(
        IReadOnlyList<BatchItem> items, int maxDegreeOfParallelism = -1)
    {
        if (items.Count == 0) return true;

        var q = ZkpSetup.CurveParams.N;

        var sumCheckDeltas = new ECPoint[items.Count];
        var sumCheckEs     = new BigInteger[items.Count];
        var equalityDeltas = new ECPoint[items.Count];
        var equalityEs     = new BigInteger[items.Count];

        bool allOk = true;
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism > 0
                ? maxDegreeOfParallelism
                : Environment.ProcessorCount
        };

        Parallel.For(0, items.Count, options, (idx, state) =>
        {
            if (state.ShouldExitCurrentIteration) return;

            var item = items[idx];
            var proof = item.RangeProof;
            var digits = proof.BitCommitments.Count;
            if (digits == 0)
            {
                System.Threading.Volatile.Write(ref allOk, false);
                state.Stop();
                return;
            }

            var baseB = proof.BitProofs[0].c.Length;
            if (baseB < 2 || (baseB & (baseB - 1)) != 0)
            {
                System.Threading.Volatile.Write(ref allOk, false);
                state.Stop();
                return;
            }
            int logB = BitOps.Log2((uint)baseB);

            for (int i = 0; i < digits; i++)
            {
                if (!VerifyOrProof(proof.BitCommitments[i].Point, proof.BitProofs[i], baseB, null))
                {
                    System.Threading.Volatile.Write(ref allOk, false);
                    state.Stop();
                    return;
                }
            }

            ECPoint sumC = proof.BitCommitments[digits - 1].Point;
            for (int i = digits - 2; i >= 0; i--)
            {
                for (int k = 0; k < logB; k++)
                    sumC = sumC.Twice();
                sumC = sumC.Add(proof.BitCommitments[i].Point);
            }

            var delta_s = item.CommitVPrime.Point.Subtract(sumC).Normalize();
            sumCheckDeltas[idx] = delta_s;
            sumCheckEs[idx] = HashPointsWithDst(
                DstSumCheck, null, delta_s, proof.SumCheckProof.R, ZkpSetup.H);

            var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(item.Threshold - 1));
            var sumCommitment = item.CommitV.Point.Add(item.CommitVPrime.Point).Normalize();
            var delta_e = sumCommitment.Subtract(targetValue).Normalize();
            equalityDeltas[idx] = delta_e;
            equalityEs[idx] = HashPointsWithDst(
                DstEquality, null, delta_e, item.EqualityProof.R, ZkpSetup.H);
        });

        if (!allOk) return false;

        var pointCount = 1 + 4 * items.Count;
        var points  = new ECPoint[pointCount];
        var scalars = new BigInteger[pointCount];

        BigInteger sCombined = BigInteger.Zero;
        int p = 1;

        for (int idx = 0; idx < items.Count; idx++)
        {
            var item = items[idx];

            var alphaSum = NextScalar();
            var alphaEq  = NextScalar();

            sCombined = sCombined.Add(alphaSum.Multiply(item.RangeProof.SumCheckProof.S)).Mod(q);
            points[p]  = item.RangeProof.SumCheckProof.R;
            scalars[p] = q.Subtract(alphaSum);
            p++;
            points[p]  = sumCheckDeltas[idx];
            scalars[p] = q.Subtract(alphaSum.Multiply(sumCheckEs[idx]).Mod(q));
            p++;

            sCombined = sCombined.Add(alphaEq.Multiply(item.EqualityProof.S)).Mod(q);
            points[p]  = item.EqualityProof.R;
            scalars[p] = q.Subtract(alphaEq);
            p++;
            points[p]  = equalityDeltas[idx];
            scalars[p] = q.Subtract(alphaEq.Multiply(equalityEs[idx]).Mod(q));
            p++;
        }

        points[0]  = ZkpSetup.H;
        scalars[0] = sCombined;

        var result = ECAlgorithms.SumOfMultiplies(points, scalars);
        return result.IsInfinity;
    }
}
