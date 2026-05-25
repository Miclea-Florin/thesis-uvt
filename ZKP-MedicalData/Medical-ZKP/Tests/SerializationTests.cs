using Xunit;
using Medical_ZKP.Services;
using Medical_ZKP.Models;
using Org.BouncyCastle.Math;

namespace Medical_ZKP.Tests;

public class SerializationTests
{
    [Fact]
    public void FullFlow_WithSerialization_ShouldVerify()
    {

        var prover = new ProverService();
        var verifier = new VerifierService();
        int value = 159;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrimeVal = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrimeVal);
        var rangeProof = prover.GenerateRangeProof(vPrimeVal, rVPrime, bits: 8);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumCommitmentPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var equalityProof = prover.GenerateEqualityProof(sumCommitmentPoint, targetValue, sumR);

        var proveResponse = new ProveResponse(
            commitV.Point.ToWire(),
            commitVPrime.Point.ToWire(),
            rangeProof.ToDto(equalityProof),
            threshold
        );

        var commitVPointDeserialized = ApiMapper.FromWirePoint(proveResponse.CommitmentV);
        var commitVPrimePointDeserialized = ApiMapper.FromWirePoint(proveResponse.CommitmentVPrime);
        var (rangeProofDeserialized, equalityProofDeserialized) = proveResponse.Proof.FromDto();

        var commitVPrimeDeserialized = new Commitment(commitVPrimePointDeserialized);

        bool isRangeValid = verifier.VerifyRangeProof(commitVPrimeDeserialized, rangeProofDeserialized);
        Assert.True(isRangeValid, "Range proof failed after serialization");

        var targetValueVerify = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumCommitmentPointVerify = commitVPointDeserialized.Add(commitVPrimePointDeserialized).Normalize();

        bool isEqualityValid = verifier.VerifyEqualityProof(sumCommitmentPointVerify, targetValueVerify, equalityProofDeserialized);

        Assert.True(isEqualityValid, "Equality proof failed after serialization");
    }

    [Fact]
    public void Optimised_FullFlow_RoundTrips()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        int value = 159;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrimeVal = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrimeVal);
        var rangeProof = prover.GenerateRangeProof(vPrimeVal, rVPrime, bits: 8);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumCommitmentPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var equalityProof = prover.GenerateEqualityProof(sumCommitmentPoint, targetValue, sumR);

        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, equalityProof);
        var json = System.Text.Json.JsonSerializer.Serialize(dto);
        var roundTripped = System.Text.Json.JsonSerializer
            .Deserialize<Medical_ZKP.Models.Optimised.ZkpProofDto>(json);
        Assert.NotNull(roundTripped);

        var (rangeRT, eqRT) = Medical_ZKP.Models.Optimised.ApiMapper.FromDto(roundTripped!);

        bool rangeOk = verifier.VerifyRangeProof(new Commitment(commitVPrime.Point), rangeRT);
        bool eqOk = verifier.VerifyEqualityProof(sumCommitmentPoint, targetValue, eqRT);

        Assert.True(rangeOk, "Optimised range proof failed after serialization");
        Assert.True(eqOk, "Optimised equality proof failed after serialization");
    }

    [Fact]
    public void Optimised_M4_FreshProof_WireUsesScalarArrays()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var (commitment, r) = prover.CommitValue(42);
        var rangeProof = prover.GenerateRangeProof(42, r, bits: 8);

        var dummyEquality = new SchnorrProof
        {
            R = ZkpSetup.H,
            S = BigInteger.One
        };

        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, dummyEquality);
        var json = System.Text.Json.JsonSerializer.Serialize(dto);

        var roundTripped = System.Text.Json.JsonSerializer
            .Deserialize<Medical_ZKP.Models.Optimised.ZkpProofDto>(json);
        Assert.NotNull(roundTripped);
        Assert.NotEmpty(roundTripped!.BitProofs);
        foreach (var or in roundTripped.BitProofs)
        {
            Assert.NotNull(or.c);
            Assert.NotNull(or.z);
            Assert.Equal(or.c.Length, or.z.Length);
        }

        Assert.DoesNotContain("\"a1\"", json);
        Assert.DoesNotContain("\"a2\"", json);
        Assert.DoesNotContain("\"c1\"", json);
        Assert.DoesNotContain("\"c2\"", json);
        Assert.DoesNotContain("\"z1\"", json);
        Assert.DoesNotContain("\"z2\"", json);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Optimised_M4_RoundTripsAtBase(int baseB)
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 159;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 16, baseB: baseB);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        foreach (var or in rangeProof.BitProofs)
        {
            Assert.Equal(baseB, or.c.Length);
            Assert.Equal(baseB, or.z.Length);
        }

        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
        var json = System.Text.Json.JsonSerializer.Serialize(dto);
        var roundTripped = System.Text.Json.JsonSerializer
            .Deserialize<Medical_ZKP.Models.Optimised.ZkpProofDto>(json);
        Assert.NotNull(roundTripped);

        var (rangeRT, eqRT) = Medical_ZKP.Models.Optimised.ApiMapper.FromDto(roundTripped!);

        Assert.True(verifier.VerifyRangeProof(commitVPrime, rangeRT),
            $"Range proof must verify after round-trip at B={baseB}.");
        Assert.True(verifier.VerifyEqualityProof(sumPoint, targetValue, eqRT),
            $"Equality proof must verify after round-trip at B={baseB}.");
    }

    [Fact]
    public void Optimised_M4_DomainSeparation_BaseRebrandingFails()
    {

        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 42;
        var (commitment, r) = prover.CommitValue(value);
        var proofAtB2 = prover.GenerateRangeProof(value, r, bits: 8, baseB: 2);

        var forged = new Medical_ZKP.Models.Optimised.ZkpProof
        {
            BitCommitments = proofAtB2.BitCommitments,
            SumCheckProof  = proofAtB2.SumCheckProof,
            BitProofs = proofAtB2.BitProofs.Select(or =>
                new Medical_ZKP.Models.Optimised.SigmaOrProof
                {
                    c = or.c.Concat(new[] { BigInteger.Zero, BigInteger.Zero }).ToArray(),
                    z = or.z.Concat(new[] { BigInteger.Zero, BigInteger.Zero }).ToArray()
                }).ToList()
        };

        Assert.False(verifier.VerifyRangeProof(commitment, forged),
            "A B=2 proof padded to look like B=4 must be rejected by the per-base DST.");
    }

    [Fact]
    public void Optimised_M2_DomainSeparation_TamperedSubProofKindFails()
    {

        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 73;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 8);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        rangeProof.SumCheckProof.R = eqProof.R;
        rangeProof.SumCheckProof.S = eqProof.S;

        bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
        Assert.False(rangeOk, "Cross-substituted Schnorr proof must fail domain-separated verification.");
    }

    [Fact]
    public void Optimised_M3_BatchVerify_AcceptsValidBatch()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
        var configs = new (int value, int threshold)[]
        {
            (35, 100),
            (12, 200),
            (199, 200),
            (0, 1),
        };

        foreach (var (value, threshold) in configs)
        {
            var (commitV, rV) = prover.CommitValue(value);
            int vPrime = threshold - 1 - value;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 8);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            items.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
            {
                CommitV         = commitV,
                CommitVPrime    = commitVPrime,
                RangeProof      = rangeProof,
                EqualityProof   = eqProof,
                Threshold       = threshold,
            });
        }

        Assert.True(verifier.VerifyAll(items), "Batched verification must accept all-valid batch.");
    }

    [Fact]
    public void Optimised_M3_BatchVerify_RejectsBatchWithOneTamperedProof()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
        var configs = new (int value, int threshold)[]
        {
            (35, 100),
            (12, 200),
            (199, 200),
            (0, 1),
        };

        for (int i = 0; i < configs.Length; i++)
        {
            var (value, threshold) = configs[i];
            var (commitV, rV) = prover.CommitValue(value);
            int vPrime = threshold - 1 - value;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 8);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            if (i == 2)
                eqProof.S = eqProof.S.Add(BigInteger.One).Mod(ZkpSetup.CurveParams.N);

            items.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
            {
                CommitV         = commitV,
                CommitVPrime    = commitVPrime,
                RangeProof      = rangeProof,
                EqualityProof   = eqProof,
                Threshold       = threshold,
            });
        }

        Assert.False(verifier.VerifyAll(items), "Batched verification must reject a batch containing a tampered proof.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Optimised_M6_ParallelProverProducesValidProofAtBase(int baseB)
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 159;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);

        var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, bits: 16, baseB: baseB);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        Assert.True(verifier.VerifyRangeProof(commitVPrime, rangeProof),
            $"Parallel prover's range proof must verify at B={baseB}.");
        Assert.True(verifier.VerifyEqualityProof(sumPoint, targetValue, eqProof),
            $"Parallel prover's equality proof must verify at B={baseB}.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void Optimised_M6_ParallelProver_ForcedDegreeStillVerifies(int maxDegree)
    {

        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 73;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);

        var rangeProof = prover.GenerateRangeProofParallel(
            vPrime, rVPrime, bits: 16, baseB: 4, maxDegreeOfParallelism: maxDegree);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        Assert.True(verifier.VerifyRangeProof(commitVPrime, rangeProof));
        Assert.True(verifier.VerifyEqualityProof(sumPoint, targetValue, eqProof));
    }

    [Fact]
    public void Optimised_M6_ParallelProver_RoundTripsThroughWire()
    {

        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 12345;
        int threshold = 60000;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, bits: 16);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
        var json = System.Text.Json.JsonSerializer.Serialize(dto);
        var roundTripped = System.Text.Json.JsonSerializer
            .Deserialize<Medical_ZKP.Models.Optimised.ZkpProofDto>(json);
        Assert.NotNull(roundTripped);

        var (rangeRT, eqRT) = Medical_ZKP.Models.Optimised.ApiMapper.FromDto(roundTripped!);
        Assert.True(verifier.VerifyRangeProof(commitVPrime, rangeRT));
        Assert.True(verifier.VerifyEqualityProof(sumPoint, targetValue, eqRT));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Optimised_M7_ParallelVerifier_AcceptsValidProofAtBase(int baseB)
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 159;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 16, baseB: baseB);

        var targetValue = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
        var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
        var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
        var eqProof = prover.GenerateEqualityProof(sumPoint, targetValue, sumR);

        Assert.True(verifier.VerifyRangeProofParallel(commitVPrime, rangeProof),
            $"Parallel verifier must accept valid proof at B={baseB}.");
        Assert.True(verifier.VerifyEqualityProof(sumPoint, targetValue, eqProof));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void Optimised_M7_ParallelVerifier_ForcedDegreeStillAccepts(int maxDegree)
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 73;
        int threshold = 200;

        var (commitV, rV) = prover.CommitValue(value);
        int vPrime = threshold - 1 - value;
        var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
        var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 16);

        Assert.True(verifier.VerifyRangeProofParallel(
            commitVPrime, rangeProof, maxDegreeOfParallelism: maxDegree));
    }

    [Fact]
    public void Optimised_M7_ParallelVerifier_RejectsTamperedProof()
    {

        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        int value = 42;
        var (commitment, r) = prover.CommitValue(value);
        var rangeProof = prover.GenerateRangeProof(value, r, bits: 16);

        rangeProof.BitProofs[0].c[0] = rangeProof.BitProofs[0].c[0].Add(BigInteger.One);

        Assert.False(verifier.VerifyRangeProofParallel(commitment, rangeProof),
            "Parallel verifier must reject a tampered OR proof.");
    }

    [Fact]
    public void Optimised_M7_VerifyAllParallel_AcceptsValidBatch()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
        var configs = new (int value, int threshold)[]
        {
            (35, 100), (12, 200), (199, 200), (0, 1),
            (1234, 5000), (5, 65000), (300, 500), (7, 8),
        };

        foreach (var (value, threshold) in configs)
        {
            var (commitV, rV) = prover.CommitValue(value);
            int vPrime = threshold - 1 - value;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 16);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            items.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
            {
                CommitV         = commitV,
                CommitVPrime    = commitVPrime,
                RangeProof      = rangeProof,
                EqualityProof   = eqProof,
                Threshold       = threshold,
            });
        }

        Assert.True(verifier.VerifyAllParallel(items),
            "Parallel batched verifier must accept an all-valid batch.");
    }

    [Fact]
    public void Optimised_M7_VerifyAllParallel_RejectsBatchWithTamperedProof()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
        var configs = new (int value, int threshold)[]
        {
            (35, 100), (12, 200), (199, 200), (0, 1),
        };

        for (int i = 0; i < configs.Length; i++)
        {
            var (value, threshold) = configs[i];
            var (commitV, rV) = prover.CommitValue(value);
            int vPrime = threshold - 1 - value;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits: 16);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            if (i == 2)
                eqProof.S = eqProof.S.Add(BigInteger.One).Mod(ZkpSetup.CurveParams.N);

            items.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
            {
                CommitV         = commitV,
                CommitVPrime    = commitVPrime,
                RangeProof      = rangeProof,
                EqualityProof   = eqProof,
                Threshold       = threshold,
            });
        }

        Assert.False(verifier.VerifyAllParallel(items),
            "Parallel batched verifier must reject a batch containing a tampered proof.");
    }
}
