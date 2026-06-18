using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Medical_ZKP.Models;

public class SignedMeasurementRecord
{

    public string IssuerId { get; set; } = string.Empty;

    public string Metric { get; set; } = string.Empty;

    public string CommitmentC { get; set; } = string.Empty;

    public string DocumentHash { get; set; } = string.Empty;

    public long IssuedAtUnix { get; set; }

    public string Signature { get; set; } = string.Empty;

    public string IssuerPublicKey { get; set; } = string.Empty;

    public byte[] CanonicalBytes()
    {
        using var ms = new MemoryStream();
        WriteField(ms, Encoding.UTF8.GetBytes(IssuerId));
        WriteField(ms, Encoding.UTF8.GetBytes(Metric));
        WriteField(ms, Encoding.UTF8.GetBytes(CommitmentC));
        WriteField(ms, Encoding.UTF8.GetBytes(DocumentHash));
        Span<byte> ts = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(ts, IssuedAtUnix);
        ms.Write(ts);
        return ms.ToArray();
    }

    internal static void WriteField(Stream s, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        s.Write(data);
    }
}

public static class BindingContext
{
    private static readonly byte[] Dst = Encoding.UTF8.GetBytes("Medical-ZKP/Optimised/v1/SigBind");

    public static byte[] Compute(SignedMeasurementRecord record, byte[]? nonce = null)
    {
        using var ms = new MemoryStream();
        SignedMeasurementRecord.WriteField(ms, Dst);
        SignedMeasurementRecord.WriteField(ms, record.CanonicalBytes());
        SignedMeasurementRecord.WriteField(ms, DecodeBase64OrEmpty(record.Signature));
        SignedMeasurementRecord.WriteField(ms, nonce ?? Array.Empty<byte>());
        return SHA256.HashData(ms.ToArray());
    }

    private static byte[] DecodeBase64OrEmpty(string s)
    {
        if (string.IsNullOrEmpty(s)) return Array.Empty<byte>();
        try { return Convert.FromBase64String(s); }
        catch { return Array.Empty<byte>(); }
    }
}

public record IssueRequest(int Value, string Metric, string? DocumentHash);

public record IssueResponse(SignedMeasurementRecord Record, HolderOpening Opening);

public record HolderOpening(int Value, string BlindingB64);

public record BoundProveRequest(
    SignedMeasurementRecord Record,
    int Value,
    string BlindingB64,
    int Threshold,
    string? NonceB64);

public record BoundProveResponse(
    SignedMeasurementRecord Record,
    string CommitmentVPrime,
    Medical_ZKP.Models.Optimised.ZkpProofDto Proof,
    int Threshold,
    string? NonceB64);

public record BoundVerifyRequest(
    SignedMeasurementRecord Record,
    string CommitmentVPrime,
    Medical_ZKP.Models.Optimised.ZkpProofDto Proof,
    int Threshold,
    string? NonceB64);
