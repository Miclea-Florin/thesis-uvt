using System.Collections.Concurrent;
using System.Security.Cryptography;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public enum AuthorityCheck
{
    Ok,
    MalformedRecord,
    UntrustedAuthority,
    InvalidSignature
}

public class AuthorityRegistry
{
    private readonly ConcurrentDictionary<string, TrustedAuthority> _byFingerprint = new();

    public static string Fingerprint(byte[] spki) =>
        Convert.ToHexString(SHA256.HashData(spki)).ToLowerInvariant();

    public static string Fingerprint(string publicKeyB64) =>
        Fingerprint(Convert.FromBase64String(publicKeyB64));

    public TrustedAuthority Trust(string authorityId, string publicKeyB64)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyB64), out _);

        var fingerprint = Fingerprint(publicKeyB64);
        var authority = new TrustedAuthority
        {
            AuthorityId = authorityId,
            PublicKeyB64 = publicKeyB64,
            Fingerprint = fingerprint
        };
        _byFingerprint[fingerprint] = authority;
        return authority;
    }

    public bool Untrust(string fingerprint) =>
        _byFingerprint.TryRemove((fingerprint ?? string.Empty).ToLowerInvariant(), out _);

    public bool IsTrusted(string publicKeyB64)
    {
        try { return _byFingerprint.ContainsKey(Fingerprint(publicKeyB64)); }
        catch { return false; }
    }

    public IReadOnlyCollection<TrustedAuthority> List() => _byFingerprint.Values.ToList();

    public AuthorityCheck CheckRecord(SignedMeasurementRecord record)
    {
        if (record is null
            || string.IsNullOrEmpty(record.Signature)
            || string.IsNullOrEmpty(record.IssuerPublicKey))
            return AuthorityCheck.MalformedRecord;

        if (!IsTrusted(record.IssuerPublicKey))
            return AuthorityCheck.UntrustedAuthority;

        return IssuerService.VerifyRecord(record)
            ? AuthorityCheck.Ok
            : AuthorityCheck.InvalidSignature;
    }
}
