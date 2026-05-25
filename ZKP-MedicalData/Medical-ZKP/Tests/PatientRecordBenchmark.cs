using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;
using Xunit;
using Xunit.Abstractions;

namespace Medical_ZKP.Tests;

public class PatientRecordBenchmark : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly HttpClient _groth16Http;
    private const int Iterations = 30;

    private static readonly string TestResultsDir = BenchmarkRunFolder.Path;

    public PatientRecordBenchmark(ITestOutputHelper output)
    {
        _out = output;
        _groth16Http = new HttpClient
        {
            BaseAddress = new Uri("http://localhost:3001"),
            Timeout = TimeSpan.FromSeconds(30)
        };
        Directory.CreateDirectory(TestResultsDir);
    }

    public void Dispose() => _groth16Http.Dispose();

    private static readonly (string Metric, int Value, int Threshold)[] MetricConfigs =
    {

        ("blood_pressure_systolic",   118,   140),
        ("blood_pressure_diastolic",   76,    90),
        ("heart_rate",                 72,   100),
        ("body_temperature_x10",      366,   375),
        ("respiratory_rate",           16,    20),
        ("oxygen_saturation",          98,   100),
        ("bmi_x10",                   256,   300),

        ("glucose_fasting",            95,   100),
        ("hba1c_x10",                  54,    57),
        ("cholesterol_total",         185,   200),
        ("cholesterol_ldl",           110,   130),
        ("cholesterol_hdl",            55,    60),
        ("triglycerides",             120,   150),
        ("hemoglobin_x10",           145,   175),
        ("wbc_count_x10",             72,   110),
        ("rbc_count_x10",             51,    58),
        ("platelet_count",           250,   400),
        ("creatinine_x10",            10,    12),
        ("egfr",                       95,   120),
    };

    [Fact]
    public async Task Benchmark_PatientRecord_Groth16()
    {
        if (!await IsGroth16Available())
        {
            _out.WriteLine("SKIP: Groth16 sidecar not reachable at localhost:3001.");
            return;
        }

        var (summary, raw) = CreateCsvBuilders("Groth16");

        PrintHeader("PATIENT RECORD — GROTH16");

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "Groth16");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0;

            for (int i = 0; i < Iterations; i++)
            {

                var sw = Stopwatch.StartNew();
                var proveResp = await _groth16Http.PostAsJsonAsync("/prove",
                    new { value, threshold });
                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(proveResp.IsSuccessStatusCode,
                    $"{metric}: prove failed – {await proveResp.Content.ReadAsStringAsync()}");

                var doc = await proveResp.Content.ReadFromJsonAsync<JsonDocument>();
                var proof = doc!.RootElement.GetProperty("proof");
                var signals = doc.RootElement.GetProperty("publicSignals")
                    .EnumerateArray().Select(e => e.GetString()!).ToArray();

                if (i == 0)
                    sizeJson = Encoding.UTF8.GetByteCount(proof.GetRawText());

                sw.Restart();
                var verifyResp = await _groth16Http.PostAsJsonAsync("/verify",
                    new { proof, publicSignals = signals });
                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                var vDoc = await verifyResp.Content.ReadFromJsonAsync<JsonDocument>();
                Assert.True(vDoc!.RootElement.GetProperty("valid").GetBoolean(),
                    $"{metric}: verification failed at iteration {i}");
            }

            const long sizeBin = 256;
            RecordMetric(summary, raw, "Groth16", metric, value, threshold,
                proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("groth16", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition()
    {
        var prover = new ProverService();
        var verifier = new VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecomposition");

        PrintHeader("PATIENT RECORD — BIT-DECOMPOSITION (Pedersen + Sigma-OR)");

        WarmUpBitDecomposition(prover, verifier, bits);

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "BitDecomposition");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0, sizeBin = 0;

            for (int i = 0; i < Iterations; i++)
            {

                var sw = Stopwatch.StartNew();

                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(
                    BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                if (i == 0)
                {
                    var dto = rangeProof.ToDto(eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                    sizeBin = ComputeBitDecompBinarySize(bits);
                }

                sw.Restart();

                bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
                bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);

                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(rangeOk, $"{metric}: range proof invalid at iteration {i}");
                Assert.True(eqOk, $"{metric}: equality proof invalid at iteration {i}");
            }

            RecordMetric(summary, raw, "BitDecomposition", metric, value, threshold,
                proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_Optimised()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimised");

        PrintHeader("PATIENT RECORD — BIT-DECOMPOSITION OPTIMISED (Pedersen + Sigma-OR, M-steps applied)");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "BitDecompositionOptimised");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0, sizeBin = 0;

            for (int i = 0; i < Iterations; i++)
            {

                var sw = Stopwatch.StartNew();

                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(
                    BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                if (i == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                    sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                }

                sw.Restart();

                bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
                bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);

                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(rangeOk, $"{metric}: range proof invalid at iteration {i}");
                Assert.True(eqOk, $"{metric}: equality proof invalid at iteration {i}");
            }

            RecordMetric(summary, raw, "BitDecompositionOptimised", metric, value, threshold,
                proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedBatch()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimisedBatch");

        PrintHeader("PATIENT RECORD — BIT-DECOMPOSITION OPTIMISED BATCHED (M3 VerifyAll)");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);

        WarmUpBitDecompositionOptimisedBatch(prover, verifier, bits);

        var validConfigs = MetricConfigs
            .Where(m => m.Value < m.Threshold)
            .ToArray();

        var proverMsPerMetric  = new double[validConfigs.Length][];
        var verifierMsPerMetric = new double[validConfigs.Length][];
        var sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
        long sizeJson = 0;

        for (int m = 0; m < validConfigs.Length; m++)
        {
            proverMsPerMetric[m]  = new double[Iterations];
            verifierMsPerMetric[m] = new double[Iterations];
        }

        for (int iter = 0; iter < Iterations; iter++)
        {

            var batchItems = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>(validConfigs.Length);

            for (int m = 0; m < validConfigs.Length; m++)
            {
                var (metric, value, threshold) = validConfigs[m];

                var sw = Stopwatch.StartNew();
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);
                sw.Stop();
                proverMsPerMetric[m][iter] = sw.Elapsed.TotalMilliseconds;

                if (iter == 0 && m == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                }

                batchItems.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
                {
                    CommitV         = commitV,
                    CommitVPrime    = commitVPrime,
                    RangeProof      = rangeProof,
                    EqualityProof   = eqProof,
                    Threshold       = threshold,
                });
            }

            var swVerify = Stopwatch.StartNew();
            bool ok = verifier.VerifyAll(batchItems);
            swVerify.Stop();
            Assert.True(ok, $"Batch verification failed at iteration {iter}");

            var perMetric = swVerify.Elapsed.TotalMilliseconds / validConfigs.Length;
            for (int m = 0; m < validConfigs.Length; m++)
                verifierMsPerMetric[m][iter] = perMetric;
        }

        for (int m = 0; m < validConfigs.Length; m++)
        {
            var (metric, value, threshold) = validConfigs[m];
            RecordMetric(summary, raw,
                "BitDecompositionOptimisedBatch", metric, value, threshold,
                proverMsPerMetric[m], verifierMsPerMetric[m], sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised_batch", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedBaseSweep()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;
        int[] bases = new[] { 2, 4, 8, 16 };

        PrintHeader("PATIENT RECORD — BIT-DECOMPOSITION BASE SWEEP (B ∈ {2, 4, 8, 16})");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);

        foreach (int baseB in bases)
        {
            var tag = $"BitDecompositionOptimisedB{baseB}";
            var (summary, raw) = CreateCsvBuilders(tag);

            foreach (var (metric, value, threshold) in MetricConfigs)
            {
                if (value >= threshold)
                {
                    WriteSkippedRow(summary, metric, value, threshold, tag);
                    continue;
                }

                var proverMs = new double[Iterations];
                var verifierMs = new double[Iterations];
                long sizeJson = 0, sizeBin = 0;

                for (int i = 0; i < Iterations; i++)
                {
                    var sw = Stopwatch.StartNew();

                    var (commitV, rV) = prover.CommitValue(value);
                    int vPrime = threshold - 1 - value;
                    var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                    var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits, baseB);

                    var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                    var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                    var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                    var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                    sw.Stop();
                    proverMs[i] = sw.Elapsed.TotalMilliseconds;

                    if (i == 0)
                    {
                        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                        sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                        sizeBin = ComputeBitDecompOptimisedBinarySize(bits, baseB);
                    }

                    sw.Restart();
                    bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
                    bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                    sw.Stop();
                    verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                    Assert.True(rangeOk, $"B={baseB} {metric}: range proof invalid at iteration {i}");
                    Assert.True(eqOk, $"B={baseB} {metric}: equality proof invalid at iteration {i}");
                }

                RecordMetric(summary, raw, tag, metric, value, threshold,
                    proverMs, verifierMs, sizeBin, sizeJson);
            }

            FlushCsv($"bitdecomposition_optimised_b{baseB}", summary, raw);
        }

        PrintFooter();
    }

    private static void WarmUpBitDecompositionOptimisedBatch(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        int bits)
    {

        for (int rep = 0; rep < 2; rep++)
        {
            var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
            for (int k = 0; k < 4; k++)
            {
                int value = 100 + k;
                int threshold = 200;
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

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
            if (!verifier.VerifyAll(items))
                throw new InvalidOperationException("Batched warm-up integrity check failed.");
        }
    }

    private static long ComputeBitDecompOptimisedBinarySize(int n, int baseB = Medical_ZKP.Services.Optimised.ProverService.DefaultBase)
    {
        const int point = 33;
        const int scalar = 32;
        int logB = (int)Math.Log2(baseB);
        int digits = (n + logB - 1) / logB;

        long size = 0;
        size += digits * point;
        size += digits * (2 * baseB * scalar);
        size += 2 * (point + scalar);
        return size;
    }

    private static void WarmUpBitDecompositionOptimised(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        int bits)
    {
        const int warmUpIterations = 3;
        const int warmupValue = 100;
        const int warmupThreshold = 200;

        for (int i = 0; i < warmUpIterations; i++)
        {
            var (commitV, rV) = prover.CommitValue(warmupValue);
            int vPrime = warmupThreshold - 1 - warmupValue;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

            var targetPoint = ZkpSetup.G.Multiply(
                BigInteger.ValueOf(warmupThreshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
            bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);

            if (!rangeOk || !eqOk)
                throw new InvalidOperationException(
                    "Optimised warm-up integrity check failed — benchmark would be meaningless.");
        }
    }

    private static (StringBuilder summary, StringBuilder raw) CreateCsvBuilders(string method)
    {
        var summary = new StringBuilder();
        summary.AppendLine(
            "Method,Metric,Value,Threshold,ValueBelowThreshold," +
            "ProverMean_ms,ProverStdDev_ms,ProverMin_ms,ProverMax_ms," +
            "VerifierMean_ms,VerifierStdDev_ms,VerifierMin_ms,VerifierMax_ms," +
            "ProofSize_binary_bytes,ProofSize_json_bytes");

        var raw = new StringBuilder();
        raw.AppendLine("Method,Metric,Value,Threshold,Phase,Iteration,Time_ms");
        return (summary, raw);
    }

    private void RecordMetric(
        StringBuilder summary, StringBuilder raw,
        string method, string metric, int value, int threshold,
        double[] proverMs, double[] verifierMs, long sizeBin, long sizeJson)
    {
        double pMean = proverMs.Average(), pStd = StdDev(proverMs);
        double vMean = verifierMs.Average(), vStd = StdDev(verifierMs);

        _out.WriteLine(
            $"  {metric,-30} | val={value,5} | T={threshold,5} | " +
            $"Prover: {pMean,8:F3} ± {pStd,6:F3} ms | " +
            $"Verifier: {vMean,8:F3} ± {vStd,6:F3} ms | " +
            $"Bin: {sizeBin,5} B | Json: {sizeJson,5} B");

        summary.AppendLine(string.Join(",",
            method, metric, value, threshold, true,
            pMean.ToString("F4"), pStd.ToString("F4"),
            proverMs.Min().ToString("F4"), proverMs.Max().ToString("F4"),
            vMean.ToString("F4"), vStd.ToString("F4"),
            verifierMs.Min().ToString("F4"), verifierMs.Max().ToString("F4"),
            sizeBin, sizeJson));

        for (int i = 0; i < Iterations; i++)
        {
            raw.AppendLine($"{method},{metric},{value},{threshold},Prover,{i + 1},{proverMs[i]:F4}");
            raw.AppendLine($"{method},{metric},{value},{threshold},Verifier,{i + 1},{verifierMs[i]:F4}");
        }
    }

    private static void WriteSkippedRow(StringBuilder summary,
        string metric, int value, int threshold, string method)
    {
        summary.AppendLine($"{method},{metric},{value},{threshold},false,,,,,,,,,,");
    }

    private static long ComputeBitDecompBinarySize(int n)
    {
        const int point = 33;
        const int scalar = 32;

        long size = 0;
        size += n * point;
        size += n * (2 * point + 4 * scalar);
        size += 2 * (point + scalar);
        return size;
    }

    private void FlushCsv(string tag, StringBuilder summary, StringBuilder raw)
    {
        var summaryPath = Path.Combine(TestResultsDir, $"patient_record_{tag}_summary.csv");
        var rawPath = Path.Combine(TestResultsDir, $"patient_record_{tag}_raw.csv");
        File.WriteAllText(summaryPath, summary.ToString());
        File.WriteAllText(rawPath, raw.ToString());

        _out.WriteLine($"\n  CSV written to:\n    {summaryPath}\n    {rawPath}");
    }

    private void PrintHeader(string title)
    {
        _out.WriteLine(new string('=', 130));
        _out.WriteLine($"  {title}   ({Iterations} iterations per metric)");
        _out.WriteLine(new string('=', 130));
    }

    private void PrintFooter()
    {
        _out.WriteLine(new string('=', 130));
    }

    private static double StdDev(double[] v)
    {
        if (v.Length < 2) return 0;
        double m = v.Average();
        return Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Length - 1));
    }

    private static void WarmUpBitDecomposition(
        ProverService prover, VerifierService verifier, int bits)
    {
        const int warmUpIterations = 3;
        const int warmupValue = 100;
        const int warmupThreshold = 200;

        for (int i = 0; i < warmUpIterations; i++)
        {
            var (commitV, rV) = prover.CommitValue(warmupValue);
            int vPrime = warmupThreshold - 1 - warmupValue;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

            var targetPoint = ZkpSetup.G.Multiply(
                BigInteger.ValueOf(warmupThreshold - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
            bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);

            if (!rangeOk || !eqOk)
                throw new InvalidOperationException(
                    "Warm-up integrity check failed — benchmark would be meaningless.");
        }
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedParallel()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimisedParallel");

        PrintHeader($"PATIENT RECORD — BIT-DECOMPOSITION OPTIMISED PARALLEL " +
                    $"(MaxDegreeOfParallelism = {Environment.ProcessorCount})");

        WarmUpBitDecompositionOptimisedParallel(prover, verifier, bits, Environment.ProcessorCount);

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "BitDecompositionOptimisedParallel");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0, sizeBin = 0;

            for (int i = 0; i < Iterations; i++)
            {
                var sw = Stopwatch.StartNew();

                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                if (i == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                    sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                }

                sw.Restart();
                bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
                bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(rangeOk, $"{metric}: parallel range proof invalid at iteration {i}");
                Assert.True(eqOk, $"{metric}: equality proof invalid at iteration {i}");
            }

            RecordMetric(summary, raw, "BitDecompositionOptimisedParallel",
                metric, value, threshold, proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised_parallel", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_ParallelDegreeSweep()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;
        int[] degrees = new[] { 1, 2, 4, 8 };

        PrintHeader($"PATIENT RECORD — PARALLEL STRONG-SCALING SWEEP " +
                    $"(MaxDegreeOfParallelism ∈ {{1, 2, 4, 8}}, machine has {Environment.ProcessorCount} cores)");

        foreach (int degree in degrees)
        {

            WarmUpBitDecompositionOptimisedParallel(prover, verifier, bits, degree);

            var tag = $"BitDecompositionOptimisedParallelD{degree}";
            var (summary, raw) = CreateCsvBuilders(tag);

            foreach (var (metric, value, threshold) in MetricConfigs)
            {
                if (value >= threshold)
                {
                    WriteSkippedRow(summary, metric, value, threshold, tag);
                    continue;
                }

                var proverMs = new double[Iterations];
                var verifierMs = new double[Iterations];
                long sizeJson = 0, sizeBin = 0;

                for (int i = 0; i < Iterations; i++)
                {
                    var sw = Stopwatch.StartNew();

                    var (commitV, rV) = prover.CommitValue(value);
                    int vPrime = threshold - 1 - value;
                    var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                    var rangeProof = prover.GenerateRangeProofParallel(
                        vPrime, rVPrime, bits, maxDegreeOfParallelism: degree);

                    var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                    var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                    var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                    var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                    sw.Stop();
                    proverMs[i] = sw.Elapsed.TotalMilliseconds;

                    if (i == 0)
                    {
                        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                        sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                        sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                    }

                    sw.Restart();
                    bool rangeOk = verifier.VerifyRangeProof(commitVPrime, rangeProof);
                    bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                    sw.Stop();
                    verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                    Assert.True(rangeOk, $"degree={degree} {metric}: parallel range proof invalid at iter {i}");
                    Assert.True(eqOk, $"degree={degree} {metric}: equality proof invalid at iter {i}");
                }

                RecordMetric(summary, raw, tag, metric, value, threshold,
                    proverMs, verifierMs, sizeBin, sizeJson);
            }

            FlushCsv($"bitdecomposition_optimised_parallel_d{degree}", summary, raw);
        }

        PrintFooter();
    }

    private static void WarmUpBitDecompositionOptimisedParallel(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        int bits, int maxDegree)
    {
        const int warmUpIterations = 3;
        for (int i = 0; i < warmUpIterations; i++)
        {
            var (commitV, rV) = prover.CommitValue(100);
            int vPrime = 200 - 1 - 100;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProofParallel(
                vPrime, rVPrime, bits, maxDegreeOfParallelism: maxDegree);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(200 - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            if (!verifier.VerifyRangeProof(commitVPrime, rangeProof) ||
                !verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof))
                throw new InvalidOperationException(
                    "Parallel warm-up integrity check failed — benchmark would be meaningless.");
        }
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedVerifierParallel()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimisedVerifierParallel");

        PrintHeader($"PATIENT RECORD — M7 PARALLEL VERIFIER (single-proof, MaxDOP = {Environment.ProcessorCount})");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);
        WarmUpBitDecompositionOptimisedVerifierParallel(prover, verifier, bits, Environment.ProcessorCount);

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "BitDecompositionOptimisedVerifierParallel");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0, sizeBin = 0;

            for (int i = 0; i < Iterations; i++)
            {
                var sw = Stopwatch.StartNew();

                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                if (i == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                    sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                }

                sw.Restart();
                bool rangeOk = verifier.VerifyRangeProofParallel(commitVPrime, rangeProof);
                bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(rangeOk, $"{metric}: parallel verifier failed at iter {i}");
                Assert.True(eqOk, $"{metric}: equality proof invalid at iter {i}");
            }

            RecordMetric(summary, raw, "BitDecompositionOptimisedVerifierParallel",
                metric, value, threshold, proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised_verifier_parallel", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedBatchParallel()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimisedBatchParallel");

        PrintHeader($"PATIENT RECORD — M7 BATCHED PARALLEL VERIFIER (MaxDOP = {Environment.ProcessorCount})");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);
        WarmUpBitDecompositionOptimisedBatchParallel(prover, verifier, bits, Environment.ProcessorCount);

        var validConfigs = MetricConfigs.Where(m => m.Value < m.Threshold).ToArray();
        var proverMsPerMetric  = new double[validConfigs.Length][];
        var verifierMsPerMetric = new double[validConfigs.Length][];
        var sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
        long sizeJson = 0;

        for (int m = 0; m < validConfigs.Length; m++)
        {
            proverMsPerMetric[m]  = new double[Iterations];
            verifierMsPerMetric[m] = new double[Iterations];
        }

        for (int iter = 0; iter < Iterations; iter++)
        {
            var batchItems = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>(validConfigs.Length);

            for (int m = 0; m < validConfigs.Length; m++)
            {
                var (metric, value, threshold) = validConfigs[m];

                var sw = Stopwatch.StartNew();
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);
                sw.Stop();
                proverMsPerMetric[m][iter] = sw.Elapsed.TotalMilliseconds;

                if (iter == 0 && m == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                }

                batchItems.Add(new Medical_ZKP.Services.Optimised.VerifierService.BatchItem
                {
                    CommitV         = commitV,
                    CommitVPrime    = commitVPrime,
                    RangeProof      = rangeProof,
                    EqualityProof   = eqProof,
                    Threshold       = threshold,
                });
            }

            var swVerify = Stopwatch.StartNew();
            bool ok = verifier.VerifyAllParallel(batchItems);
            swVerify.Stop();
            Assert.True(ok, $"Parallel batched verification failed at iteration {iter}");

            var perMetric = swVerify.Elapsed.TotalMilliseconds / validConfigs.Length;
            for (int m = 0; m < validConfigs.Length; m++)
                verifierMsPerMetric[m][iter] = perMetric;
        }

        for (int m = 0; m < validConfigs.Length; m++)
        {
            var (metric, value, threshold) = validConfigs[m];
            RecordMetric(summary, raw,
                "BitDecompositionOptimisedBatchParallel", metric, value, threshold,
                proverMsPerMetric[m], verifierMsPerMetric[m], sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised_batch_parallel", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_ParallelVerifierDegreeSweep()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;
        int[] degrees = new[] { 1, 2, 4, 8 };

        PrintHeader($"PATIENT RECORD — M7 PARALLEL VERIFIER STRONG-SCALING " +
                    $"(MaxDOP ∈ {{1, 2, 4, 8}}, machine has {Environment.ProcessorCount} cores)");

        foreach (int degree in degrees)
        {
            WarmUpBitDecompositionOptimisedVerifierParallel(prover, verifier, bits, degree);

            var tag = $"BitDecompositionOptimisedVerifierParallelD{degree}";
            var (summary, raw) = CreateCsvBuilders(tag);

            foreach (var (metric, value, threshold) in MetricConfigs)
            {
                if (value >= threshold)
                {
                    WriteSkippedRow(summary, metric, value, threshold, tag);
                    continue;
                }

                var proverMs = new double[Iterations];
                var verifierMs = new double[Iterations];
                long sizeJson = 0, sizeBin = 0;

                for (int i = 0; i < Iterations; i++)
                {
                    var sw = Stopwatch.StartNew();

                    var (commitV, rV) = prover.CommitValue(value);
                    int vPrime = threshold - 1 - value;
                    var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                    var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

                    var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                    var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                    var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                    var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                    sw.Stop();
                    proverMs[i] = sw.Elapsed.TotalMilliseconds;

                    if (i == 0)
                    {
                        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                        sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                        sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                    }

                    sw.Restart();
                    bool rangeOk = verifier.VerifyRangeProofParallel(
                        commitVPrime, rangeProof, maxDegreeOfParallelism: degree);
                    bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                    sw.Stop();
                    verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                    Assert.True(rangeOk, $"degree={degree} {metric}: parallel verifier failed at iter {i}");
                    Assert.True(eqOk);
                }

                RecordMetric(summary, raw, tag, metric, value, threshold,
                    proverMs, verifierMs, sizeBin, sizeJson);
            }

            FlushCsv($"bitdecomposition_optimised_verifier_parallel_d{degree}", summary, raw);
        }

        PrintFooter();
    }

    private static void WarmUpBitDecompositionOptimisedVerifierParallel(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        int bits, int maxDegree)
    {
        const int warmUpIterations = 3;
        for (int i = 0; i < warmUpIterations; i++)
        {
            var (commitV, rV) = prover.CommitValue(100);
            int vPrime = 200 - 1 - 100;
            var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
            var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

            var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(200 - 1));
            var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
            var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
            var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

            if (!verifier.VerifyRangeProofParallel(commitVPrime, rangeProof, maxDegree) ||
                !verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof))
                throw new InvalidOperationException(
                    "Parallel verifier warm-up integrity check failed.");
        }
    }

    private static void WarmUpBitDecompositionOptimisedBatchParallel(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier,
        int bits, int maxDegree)
    {
        for (int rep = 0; rep < 2; rep++)
        {
            var items = new List<Medical_ZKP.Services.Optimised.VerifierService.BatchItem>();
            for (int k = 0; k < 4; k++)
            {
                int value = 100 + k;
                int threshold = 200;
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, bits);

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
            if (!verifier.VerifyAllParallel(items, maxDegree))
                throw new InvalidOperationException(
                    "Parallel batched verifier warm-up integrity check failed.");
        }
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedFullyParallel()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;

        var (summary, raw) = CreateCsvBuilders("BitDecompositionOptimisedFullyParallel");

        PrintHeader($"PATIENT RECORD — M6+M7 FULLY PARALLEL " +
                    $"(parallel prover + parallel verifier, MaxDOP = {Environment.ProcessorCount})");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);
        WarmUpBitDecompositionOptimisedParallel(prover, verifier, bits, Environment.ProcessorCount);
        WarmUpBitDecompositionOptimisedVerifierParallel(prover, verifier, bits, Environment.ProcessorCount);

        foreach (var (metric, value, threshold) in MetricConfigs)
        {
            if (value >= threshold)
            {
                WriteSkippedRow(summary, metric, value, threshold, "BitDecompositionOptimisedFullyParallel");
                continue;
            }

            var proverMs = new double[Iterations];
            var verifierMs = new double[Iterations];
            long sizeJson = 0, sizeBin = 0;

            for (int i = 0; i < Iterations; i++)
            {
                var sw = Stopwatch.StartNew();

                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, bits);

                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                sw.Stop();
                proverMs[i] = sw.Elapsed.TotalMilliseconds;

                if (i == 0)
                {
                    var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                    sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                    sizeBin = ComputeBitDecompOptimisedBinarySize(bits);
                }

                sw.Restart();
                bool rangeOk = verifier.VerifyRangeProofParallel(commitVPrime, rangeProof);
                bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                sw.Stop();
                verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                Assert.True(rangeOk, $"{metric}: fully-parallel verifier failed at iter {i}");
                Assert.True(eqOk);
            }

            RecordMetric(summary, raw, "BitDecompositionOptimisedFullyParallel",
                metric, value, threshold, proverMs, verifierMs, sizeBin, sizeJson);
        }

        PrintFooter();
        FlushCsv("bitdecomposition_optimised_fully_parallel", summary, raw);
    }

    [Fact]
    public void Benchmark_PatientRecord_BitDecomposition_OptimisedFullyParallel_BaseSweep()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();
        const int bits = 16;
        int[] bases = new[] { 2, 4 };

        PrintHeader($"PATIENT RECORD — M6+M7 FULLY PARALLEL, BASE SWEEP B \u2208 {{2, 4}} " +
                    $"(MaxDOP = {Environment.ProcessorCount})");

        WarmUpBitDecompositionOptimised(prover, verifier, bits);
        WarmUpBitDecompositionOptimisedParallel(prover, verifier, bits, Environment.ProcessorCount);
        WarmUpBitDecompositionOptimisedVerifierParallel(prover, verifier, bits, Environment.ProcessorCount);

        foreach (int baseB in bases)
        {
            var tag = $"BitDecompositionOptimisedFullyParallelB{baseB}";
            var (summary, raw) = CreateCsvBuilders(tag);

            foreach (var (metric, value, threshold) in MetricConfigs)
            {
                if (value >= threshold)
                {
                    WriteSkippedRow(summary, metric, value, threshold, tag);
                    continue;
                }

                var proverMs = new double[Iterations];
                var verifierMs = new double[Iterations];
                long sizeJson = 0, sizeBin = 0;

                for (int i = 0; i < Iterations; i++)
                {
                    var sw = Stopwatch.StartNew();

                    var (commitV, rV) = prover.CommitValue(value);
                    int vPrime = threshold - 1 - value;
                    var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                    var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, bits, baseB);

                    var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                    var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                    var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                    var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);

                    sw.Stop();
                    proverMs[i] = sw.Elapsed.TotalMilliseconds;

                    if (i == 0)
                    {
                        var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                        sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                        sizeBin = ComputeBitDecompOptimisedBinarySize(bits, baseB);
                    }

                    sw.Restart();
                    bool rangeOk = verifier.VerifyRangeProofParallel(commitVPrime, rangeProof);
                    bool eqOk = verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                    sw.Stop();
                    verifierMs[i] = sw.Elapsed.TotalMilliseconds;

                    Assert.True(rangeOk, $"B={baseB} {metric}: fully-parallel range proof invalid at iter {i}");
                    Assert.True(eqOk, $"B={baseB} {metric}: equality proof invalid at iter {i}");
                }

                RecordMetric(summary, raw, tag, metric, value, threshold,
                    proverMs, verifierMs, sizeBin, sizeJson);
            }

            FlushCsv($"bitdecomposition_optimised_fully_parallel_b{baseB}", summary, raw);
        }

        PrintFooter();
    }

    private async Task<bool> IsGroth16Available()
    {
        try
        {
            var resp = await _groth16Http.GetAsync("/health");
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }
}
