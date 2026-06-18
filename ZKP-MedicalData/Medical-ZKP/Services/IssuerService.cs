using System.Security.Cryptography;
using Medical_ZKP.Models;
using Org.BouncyCastle.Math;

namespace Medical_ZKP.Services;

public class IssuerService
{
    private readonly ECDsa _key;
    private readonly Optimised.ProverService _prover;

    public string IssuerId { get; }

    public string PublicKeyB64 { get; }

    public IssuerService(
        Optimised.ProverService prover,
        AuthorityRegistry? registry = null,
        string? id = null,
        string? seed = null)
    {
        _prover = prover;
        IssuerId = string.IsNullOrWhiteSpace(id) ? "Mock Healthcare CA" : id;

        _key = string.IsNullOrWhiteSpace(seed)
            ? ECDsa.Create(ECCurve.NamedCurves.nistP256)
            : CreateDeterministicKey(seed);

        PublicKeyB64 = Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

        registry?.Trust(IssuerId, PublicKeyB64);
    }

    private static ECDsa CreateDeterministicKey(string seed)
    {
        var p256 = Org.BouncyCastle.Asn1.Sec.SecNamedCurves.GetByName("secp256r1");
        var digest = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(seed));

        var d = new BigInteger(1, digest)
            .Mod(p256.N.Subtract(BigInteger.One))
            .Add(BigInteger.One);
        var q = p256.G.Multiply(d).Normalize();

        var ecParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = ToFixedWidth(d, 32),
            Q = new System.Security.Cryptography.ECPoint
            {
                X = q.AffineXCoord.GetEncoded(),
                Y = q.AffineYCoord.GetEncoded(),
            },
        };
        return ECDsa.Create(ecParams);
    }

    private static byte[] ToFixedWidth(BigInteger value, int length)
    {
        var bytes = value.ToByteArrayUnsigned();
        if (bytes.Length == length) return bytes;
        var padded = new byte[length];
        Array.Copy(bytes, 0, padded, length - bytes.Length, bytes.Length);
        return padded;
    }

    public (SignedMeasurementRecord record, int value, BigInteger blinding) Issue(
        int value, string metric, string? documentHash)
    {
        var (commitment, r) = _prover.CommitValue(value);

        var record = new SignedMeasurementRecord
        {
            IssuerId = IssuerId,
            Metric = metric ?? string.Empty,
            CommitmentC = ApiMapper.ToWire(commitment.Point),
            DocumentHash = documentHash ?? string.Empty,
            IssuedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            IssuerPublicKey = PublicKeyB64
        };

        record.Signature = Convert.ToBase64String(
            _key.SignData(record.CanonicalBytes(), HashAlgorithmName.SHA256));

        return (record, value, r);
    }

    public static bool VerifyRecord(SignedMeasurementRecord record)
    {
        if (record is null
            || string.IsNullOrEmpty(record.Signature)
            || string.IsNullOrEmpty(record.IssuerPublicKey))
            return false;

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(
                Convert.FromBase64String(record.IssuerPublicKey), out _);
            return ecdsa.VerifyData(
                record.CanonicalBytes(),
                Convert.FromBase64String(record.Signature),
                HashAlgorithmName.SHA256);
        }
        catch
        {
            return false;
        }
    }
}
