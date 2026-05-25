using Medical_ZKP.Services;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;

namespace Medical_ZKP.Models;

public record ProveRequest(int Value, int Threshold);

public record ProveResponse(string CommitmentV, string CommitmentVPrime, ZkpProofDto Proof, int Threshold);

public record VerifyRequest(string CommitmentV, string CommitmentVPrime, ZkpProofDto Proof, int Threshold);

public record VerifyResponse(bool IsValid, string Message, int Threshold);

public class ZkpProofDto
{
    public List<string> BitCommitments { get; set; } = new();
    public List<SigmaOrProofDto> BitProofs { get; set; } = new();
    public SchnorrProofDto SumCheckProof { get; set; } = new();
    public SchnorrProofDto EqualityProof { get; set; } = new();
}

public class SigmaOrProofDto
{
    public string A1 { get; set; } = string.Empty;
    public string A2 { get; set; } = string.Empty;
    public string c1 { get; set; } = string.Empty;
    public string c2 { get; set; } = string.Empty;
    public string z1 { get; set; } = string.Empty;
    public string z2 { get; set; } = string.Empty;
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

    [Obsolete("Use ToWire(ECPoint). Output is now base64; the name is preserved only for source compatibility.")]
    public static string ToHex(this ECPoint point) => point.ToWire();

    [Obsolete("Use ToWire(BigInteger). Output is now base64; the name is preserved only for source compatibility.")]
    public static string ToHex(this BigInteger bi) => bi.ToWire();

    [Obsolete("Use FromWirePoint. Both base64 and legacy hex inputs are accepted.")]
    public static ECPoint FromHexPoint(string s) => FromWirePoint(s);

    [Obsolete("Use FromWireBigInt. Both base64 and legacy hex inputs are accepted.")]
    public static BigInteger FromHexBigInt(string s) => FromWireBigInt(s);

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
                A1 = p.A1.ToWire(),
                A2 = p.A2.ToWire(),
                c1 = p.c1.ToWire(),
                c2 = p.c2.ToWire(),
                z1 = p.z1.ToWire(),
                z2 = p.z2.ToWire()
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
                A1 = FromWirePoint(p.A1),
                A2 = FromWirePoint(p.A2),
                c1 = FromWireBigInt(p.c1),
                c2 = FromWireBigInt(p.c2),
                z1 = FromWireBigInt(p.z1),
                z2 = FromWireBigInt(p.z2)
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
