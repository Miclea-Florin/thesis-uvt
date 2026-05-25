using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public class VerifierService
{

    public bool VerifyRangeProof(Commitment commitment, ZkpProof proof)
    {
        try
        {
            var bits = proof.BitCommitments.Count;
            if (bits == 0)
            {
                Console.WriteLine("Range proof has no bit commitments.");
                return false;
            }

            for (int i = 0; i < bits; i++)
            {
                var Ci = proof.BitCommitments[i].Point;
                var bitProof = proof.BitProofs[i];

                if (!VerifyOrProof(Ci, bitProof))
                {
                    Console.WriteLine($"Bit proof {i} failed.");
                    return false;
                }
            }

            ECPoint sumC = proof.BitCommitments[bits - 1].Point;
            for (int i = bits - 2; i >= 0; i--)
            {
                sumC = sumC.Twice().Add(proof.BitCommitments[i].Point);
            }

            var delta = commitment.Point.Subtract(sumC).Normalize();

            var schnorr = proof.SumCheckProof;
            var e = HashPoints(delta, schnorr.R, ZkpSetup.H);

            var sH = ZkpSetup.H.Multiply(schnorr.S);
            var R_plus_eDelta = schnorr.R.Add(delta.Multiply(e));

            if (!sH.Equals(R_plus_eDelta))
            {
                Console.WriteLine("Sum check failed.");
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Verification error: {ex.Message}");
            return false;
        }
    }

    private bool VerifyOrProof(ECPoint C, SigmaOrProof proof)
    {

        var c = HashPoints(proof.A1, proof.A2, C);
        var cSum = proof.c1.Add(proof.c2).Mod(ZkpSetup.CurveParams.N);

        if (!c.Equals(cSum))
            return false;

        var z1H = ZkpSetup.H.Multiply(proof.z1);
        var A1_plus_c1C = proof.A1.Add(C.Multiply(proof.c1));

        if (!z1H.Equals(A1_plus_c1C))
            return false;

        var z2H = ZkpSetup.H.Multiply(proof.z2);
        var C_minus_G = C.Subtract(ZkpSetup.G);
        var A2_plus_c2CminusG = proof.A2.Add(C_minus_G.Multiply(proof.c2));

        if (!z2H.Equals(A2_plus_c2CminusG))
            return false;

        return true;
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

    public bool VerifyEqualityProof(ECPoint C, ECPoint TargetValue, SchnorrProof proof)
    {

        var delta = C.Subtract(TargetValue).Normalize();
        var e = HashPoints(delta, proof.R, ZkpSetup.H);

        var sH = ZkpSetup.H.Multiply(proof.S);
        var R_plus_eDelta = proof.R.Add(delta.Multiply(e));

        return sH.Equals(R_plus_eDelta);
    }
}
