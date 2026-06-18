using Xunit;
using Medical_ZKP.Models;
using Medical_ZKP.Services;
using OptProver = Medical_ZKP.Services.Optimised.ProverService;

namespace Medical_ZKP.Tests;

public class AuthorityWhitelistTests
{
    [Fact]
    public void TrustedIssuer_PassesCheck()
    {
        var registry = new AuthorityRegistry();
        var issuer = new IssuerService(new OptProver(), registry);
        var (record, _, _) = issuer.Issue(150, "cholesterol_ldl", null);

        Assert.Equal(AuthorityCheck.Ok, registry.CheckRecord(record));
    }

    [Fact]
    public void UntrustedIssuer_WithValidSelfSignature_IsRejected()
    {
        var registry = new AuthorityRegistry();

        var rogue = new IssuerService(new OptProver());
        var (record, _, _) = rogue.Issue(150, "cholesterol_ldl", null);

        Assert.True(IssuerService.VerifyRecord(record));
        Assert.Equal(AuthorityCheck.UntrustedAuthority, registry.CheckRecord(record));
    }

    [Fact]
    public void Trust_ThenUntrust_TogglesAcceptance()
    {
        var registry = new AuthorityRegistry();
        var rogue = new IssuerService(new OptProver());
        var (record, _, _) = rogue.Issue(150, "cholesterol_ldl", null);

        Assert.Equal(AuthorityCheck.UntrustedAuthority, registry.CheckRecord(record));

        var authority = registry.Trust("Partner Lab", record.IssuerPublicKey);
        Assert.Equal(AuthorityCheck.Ok, registry.CheckRecord(record));

        Assert.True(registry.Untrust(authority.Fingerprint));
        Assert.Equal(AuthorityCheck.UntrustedAuthority, registry.CheckRecord(record));
    }

    [Fact]
    public void TamperedRecord_FromTrustedKey_FailsSignature()
    {
        var registry = new AuthorityRegistry();
        var issuer = new IssuerService(new OptProver(), registry);
        var (record, _, _) = issuer.Issue(150, "cholesterol_ldl", null);

        record.Metric = "hba1c";
        Assert.Equal(AuthorityCheck.InvalidSignature, registry.CheckRecord(record));
    }

    [Fact]
    public void AttackerWithSameNameDifferentKey_IsRejected()
    {
        var registry = new AuthorityRegistry();
        var legit = new IssuerService(new OptProver(), registry);

        var attacker = new IssuerService(new OptProver());
        var (record, _, _) = attacker.Issue(150, "cholesterol_ldl", null);

        Assert.Equal(legit.IssuerId, record.IssuerId);
        Assert.NotEqual(legit.PublicKeyB64, attacker.PublicKeyB64);
        Assert.True(IssuerService.VerifyRecord(record));
        Assert.Equal(AuthorityCheck.UntrustedAuthority, registry.CheckRecord(record));
    }

    [Fact]
    public void Fingerprint_IsStableForSameKey()
    {
        var issuer = new IssuerService(new OptProver());
        Assert.Equal(
            AuthorityRegistry.Fingerprint(issuer.PublicKeyB64),
            AuthorityRegistry.Fingerprint(issuer.PublicKeyB64));
    }

    [Fact]
    public void ConfiguredSeed_ProducesDeterministicIssuerKey()
    {
        const string seed = "medical-zkp/dev-issuer/v1";

        var a = new IssuerService(new OptProver(), null, "Mock Healthcare CA", seed);
        var b = new IssuerService(new OptProver(), null, "Mock Healthcare CA", seed);
        Assert.Equal(a.PublicKeyB64, b.PublicKeyB64);
        Assert.Equal(
            AuthorityRegistry.Fingerprint(a.PublicKeyB64),
            AuthorityRegistry.Fingerprint(b.PublicKeyB64));

        var c = new IssuerService(new OptProver(), null, "Mock Healthcare CA", "a-different-seed");
        Assert.NotEqual(a.PublicKeyB64, c.PublicKeyB64);
    }

    [Fact]
    public void SeededIssuer_SignsRecordsThatVerifyAndAreTrusted()
    {
        var registry = new AuthorityRegistry();
        var issuer = new IssuerService(new OptProver(), registry, "Mock Healthcare CA", "seed-xyz");

        var (record, _, _) = issuer.Issue(150, "cholesterol_ldl", null);
        Assert.True(IssuerService.VerifyRecord(record));
        Assert.Equal(AuthorityCheck.Ok, registry.CheckRecord(record));
    }
}
