using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;

namespace Medical_ZKP.Models.Optimised;

public record ProveResponseOptimised(
    string CommitmentV,
    string CommitmentVPrime,
    ZkpProofDto Proof,
    int Threshold);

public record VerifyRequestOptimised(
    string CommitmentV,
    string CommitmentVPrime,
    ZkpProofDto Proof,
    int Threshold);

public class ZkpProofDto
{
    public List<string> BitCommitments { get; set; } = new();
    public List<SigmaOrProofDto> BitProofs { get; set; } = new();
    public SchnorrProofDto SumCheckProof { get; set; } = new();
    public SchnorrProofDto EqualityProof { get; set; } = new();
}

public class SigmaOrProofDto
{
    public string[] c { get; set; } = Array.Empty<string>();
    public string[] z { get; set; } = Array.Empty<string>();
}

public class SchnorrProofDto
{
    public string R { get; set; } = string.Empty;
    public string S { get; set; } = string.Empty;
}

public static class ApiMapper
{
    public static string ToWire(this ECPoint point) =>
        Convert.ToBase64String(point.GetEncoded(true));

    public static string ToWire(this BigInteger bi) =>
        Convert.ToBase64String(bi.ToByteArrayUnsigned());

    public static ECPoint FromWirePoint(string s) =>
        ZkpSetup.CurveParams.Curve.DecodePoint(DecodeBytes(s));

    public static BigInteger FromWireBigInt(string s)
    {
        if (IsHexAlphabet(s))
            return new BigInteger(s, 16);
        return new BigInteger(1, Convert.FromBase64String(s));
    }

    private static byte[] DecodeBytes(string s)
    {
        if (s.Length > 0 && (s.Length & 1) == 0 && IsHexAlphabet(s))
            return Convert.FromHexString(s);
        return Convert.FromBase64String(s);
    }

    private static bool IsHexAlphabet(string s)
    {
        if (s.Length == 0) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            bool isHex = (ch >= '0' && ch <= '9')
                      || (ch >= 'a' && ch <= 'f')
                      || (ch >= 'A' && ch <= 'F');
            if (!isHex) return false;
        }
        return true;
    }

    public static ZkpProofDto ToDto(this ZkpProof proof, SchnorrProof equalityProof)
    {
        return new ZkpProofDto
        {
            BitCommitments = proof.BitCommitments.Select(c => c.Point.ToWire()).ToList(),
            BitProofs = proof.BitProofs.Select(p => new SigmaOrProofDto
            {
                c = p.c.Select(x => x.ToWire()).ToArray(),
                z = p.z.Select(x => x.ToWire()).ToArray()
            }).ToList(),
            SumCheckProof = new SchnorrProofDto
            {
                R = proof.SumCheckProof.R.ToWire(),
                S = proof.SumCheckProof.S.ToWire()
            },
            EqualityProof = new SchnorrProofDto
            {
                R = equalityProof.R.ToWire(),
                S = equalityProof.S.ToWire()
            }
        };
    }

    public static (ZkpProof rangeProof, SchnorrProof equalityProof) FromDto(this ZkpProofDto dto)
    {
        var rangeProof = new ZkpProof
        {
            BitCommitments = dto.BitCommitments.Select(h => new Commitment(FromWirePoint(h))).ToList(),
            BitProofs = dto.BitProofs.Select(p => new SigmaOrProof
            {
                c = p.c.Select(FromWireBigInt).ToArray(),
                z = p.z.Select(FromWireBigInt).ToArray()
            }).ToList(),
            SumCheckProof = new SchnorrProof
            {
                R = FromWirePoint(dto.SumCheckProof.R),
                S = FromWireBigInt(dto.SumCheckProof.S)
            }
        };

        var equalityProof = new SchnorrProof
        {
            R = FromWirePoint(dto.EqualityProof.R),
            S = FromWireBigInt(dto.EqualityProof.S)
        };

        return (rangeProof, equalityProof);
    }
}
