using Xunit;
using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC;
using OptProver = Medical_ZKP.Services.Optimised.ProverService;
using OptVerifier = Medical_ZKP.Services.Optimised.VerifierService;
using OptZkpProof = Medical_ZKP.Models.Optimised.ZkpProof;

namespace Medical_ZKP.Tests;

public class SignatureBindingTests
{
    private static (ECPoint commitV, Commitment commitVPrime, OptZkpProof range, SchnorrProof equality)
        BoundProve(OptProver prover, int value, BigInteger r, int threshold, byte[]? context)
    {
        var commitV = ECAlgorithms.SumOfTwoMultiplies(
            ZkpSetup.G, BigInteger.ValueOf(value), ZkpSetup.H, r).Normalize();

        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var range = prover.GenerateRangeProof(vPrime, rVPrime, bits: 8, context: context);

        var target = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Add(commitVPrime.Point).Normalize();
        var sumR = r.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var equality = prover.GenerateEqualityProof(sumPoint, target, sumR, context);

        return (commitV, commitVPrime, range, equality);
    }

    private static bool BoundVerify(
        OptVerifier verifier, ECPoint commitV, Commitment commitVPrime,
        OptZkpProof range, SchnorrProof equality, int threshold, byte[]? context)
    {
        if (!verifier.VerifyRangeProof(commitVPrime, range, context)) return false;
        var target = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Add(commitVPrime.Point).Normalize();
        return verifier.VerifyEqualityProof(sumPoint, target, equality, context);
    }

    [Fact]
    public void BoundProof_HappyPath_Verifies()
    {
        var issuer = new IssuerService(new OptProver());
        var (record, value, r) = issuer.Issue(150, "cholesterol_ldl", null);

        var signedC = ApiMapper.FromWirePoint(record.CommitmentC).Normalize();

        Assert.True(IssuerService.VerifyRecord(record));

        var prover = new OptProver();
        var verifier = new OptVerifier();
        var context = BindingContext.Compute(record, null);

        var (commitV, cvp, range, eq) = BoundProve(prover, value, r, 200, context);
        Assert.True(commitV.Equals(signedC));
        Assert.True(BoundVerify(verifier, commitV, cvp, range, eq, 200, context));
    }

    [Fact]
    public void BoundProof_VerifiedWithDifferentContext_Rejected()
    {
        var issuer = new IssuerService(new OptProver());
        var (record, value, r) = issuer.Issue(150, "cholesterol_ldl", null);

        var prover = new OptProver();
        var verifier = new OptVerifier();

        var contextA = BindingContext.Compute(record, null);
        var (commitV, cvp, range, eq) = BoundProve(prover, value, r, 200, contextA);

        var contextOther = BindingContext.Compute(record, new byte[] { 1, 2, 3 });
        Assert.False(BoundVerify(verifier, commitV, cvp, range, eq, 200, contextOther));
    }

    [Fact]
    public void UnboundProof_RejectedUnderContext_BoundProof_RejectedUnbound()
    {
        var prover = new OptProver();
        var verifier = new OptVerifier();
        int value = 150, threshold = 200;
        var r = ZkpSetup.GetRandomScalar();
        var context = System.Security.Cryptography.SHA256.HashData(new byte[] { 9 });

        var (cvU, cvpU, rangeU, eqU) = BoundProve(prover, value, r, threshold, null);
        Assert.True(BoundVerify(verifier, cvU, cvpU, rangeU, eqU, threshold, null));
        Assert.False(BoundVerify(verifier, cvU, cvpU, rangeU, eqU, threshold, context));

        var (cvB, cvpB, rangeB, eqB) = BoundProve(prover, value, r, threshold, context);
        Assert.True(BoundVerify(verifier, cvB, cvpB, rangeB, eqB, threshold, context));
        Assert.False(BoundVerify(verifier, cvB, cvpB, rangeB, eqB, threshold, null));
    }

    [Fact]
    public void TamperedRecord_FailsSignatureVerification()
    {
        var issuer = new IssuerService(new OptProver());
        var (record, _, _) = issuer.Issue(150, "cholesterol_ldl", null);

        Assert.True(IssuerService.VerifyRecord(record));
        record.Metric = "hba1c";
        Assert.False(IssuerService.VerifyRecord(record));
    }

    [Fact]
    public void RecordResignedWithDifferentKey_FailsVerification()
    {
        var issuerA = new IssuerService(new OptProver());
        var (record, _, _) = issuerA.Issue(150, "cholesterol_ldl", null);

        var issuerB = new IssuerService(new OptProver());
        record.IssuerPublicKey = issuerB.PublicKeyB64;
        Assert.False(IssuerService.VerifyRecord(record));
    }
}
