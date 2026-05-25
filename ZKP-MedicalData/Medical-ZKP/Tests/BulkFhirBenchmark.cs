using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Org.BouncyCastle.Math;
using Xunit;
using Xunit.Abstractions;

namespace Medical_ZKP.Tests;

public sealed class BulkFhirBenchmark : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly HttpClient _groth16Http;

    private const int IterationsPerPatient = 3;
    private const int DefaultMaxPatients = 1000;
    private const int Bits = 16;

    private static readonly string BulkRoot = Path.GetFullPath(
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "..", "..", "..", "..", "..", "test_results", "bulk_fhir"));
    private static readonly string CacheDir = Path.Combine(BulkRoot, "_cache");

    private static readonly Dictionary<string, int> Thresholds = new(StringComparer.Ordinal)
    {
        { "blood_pressure_systolic",     140 },
        { "blood_pressure_diastolic",     90 },
        { "heart_rate",                  100 },
        { "body_temperature_x10",        375 },
        { "respiratory_rate",             20 },
        { "oxygen_saturation",           100 },
        { "bmi_x10",                     300 },
        { "glucose_fasting",             100 },
        { "hba1c_x10",                    57 },
        { "cholesterol_total",           200 },
        { "cholesterol_ldl",             130 },
        { "cholesterol_hdl",              60 },
        { "triglycerides",               150 },
        { "hemoglobin_x10",              175 },
        { "wbc_count_x10",               110 },
        { "rbc_count_x10",                58 },
        { "platelet_count",              400 },
        { "creatinine_x10",               12 },
        { "egfr",                        120 },
    };

    public BulkFhirBenchmark(ITestOutputHelper output)
    {
        _out = output;
        _groth16Http = new HttpClient
        {
            BaseAddress = new Uri("http://localhost:3001"),
            Timeout = TimeSpan.FromSeconds(30)
        };
        Directory.CreateDirectory(BulkRoot);
        Directory.CreateDirectory(CacheDir);
    }

    public void Dispose() => _groth16Http.Dispose();

    [Fact]
    public void Bulk_BitDecomposition_Baseline()
    {
        var prover = new ProverService();
        var verifier = new VerifierService();

        WarmUpBaseline(prover, verifier);
        RunBulkBenchmark(
            tag: "bulk_fhir_baseline",
            method: "BulkFhirBaseline",
            proveAndVerify: (int value, int threshold, out int sizeBin, out long sizeJson, out double proveMs, out double verifyMs) =>
            {
                var sw = Stopwatch.StartNew();
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProof(vPrime, rVPrime, Bits);
                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);
                sw.Stop();
                proveMs = sw.Elapsed.TotalMilliseconds;

                var dto = rangeProof.ToDto(eqProof);
                sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                sizeBin = (int)ComputeBaselineBinarySize(Bits);

                sw.Restart();
                bool ok = verifier.VerifyRangeProof(commitVPrime, rangeProof)
                       && verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                sw.Stop();
                verifyMs = sw.Elapsed.TotalMilliseconds;
                return ok;
            });
    }

    [Fact]
    public void Bulk_BitDecomposition_OptimisedFullyParallel()
    {
        var prover = new Medical_ZKP.Services.Optimised.ProverService();
        var verifier = new Medical_ZKP.Services.Optimised.VerifierService();

        WarmUpOptimisedFullyParallel(prover, verifier);
        RunBulkBenchmark(
            tag: "bulk_fhir_optimised_fully_parallel",
            method: "BulkFhirOptimisedFullyParallel",
            proveAndVerify: (int value, int threshold, out int sizeBin, out long sizeJson, out double proveMs, out double verifyMs) =>
            {
                var sw = Stopwatch.StartNew();
                var (commitV, rV) = prover.CommitValue(value);
                int vPrime = threshold - 1 - value;
                var (commitVPrime, rVPrime) = prover.CommitValue(vPrime);
                var rangeProof = prover.GenerateRangeProofParallel(vPrime, rVPrime, Bits);
                var targetPoint = ZkpSetup.G.Multiply(BigInteger.ValueOf(threshold - 1));
                var sumPoint = commitV.Point.Add(commitVPrime.Point).Normalize();
                var sumR = rV.Add(rVPrime).Mod(ZkpSetup.CurveParams.N);
                var eqProof = prover.GenerateEqualityProof(sumPoint, targetPoint, sumR);
                sw.Stop();
                proveMs = sw.Elapsed.TotalMilliseconds;

                var dto = Medical_ZKP.Models.Optimised.ApiMapper.ToDto(rangeProof, eqProof);
                sizeJson = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(dto));
                sizeBin = (int)ComputeOptimisedBinarySize(Bits);

                sw.Restart();
                bool ok = verifier.VerifyRangeProofParallel(commitVPrime, rangeProof)
                       && verifier.VerifyEqualityProof(sumPoint, targetPoint, eqProof);
                sw.Stop();
                verifyMs = sw.Elapsed.TotalMilliseconds;
                return ok;
            });
    }

    [Fact]
    public async Task Bulk_Groth16()
    {
        if (!await IsGroth16Available())
        {
            _out.WriteLine("SKIP: Groth16 sidecar not reachable at localhost:3001.");
            return;
        }
        await WarmUpGroth16();

        await RunBulkBenchmarkAsync(
            tag: "bulk_fhir_groth16",
            method: "BulkFhirGroth16",
            proveAndVerify: async (value, threshold) =>
            {
                var sw = Stopwatch.StartNew();
                var proveResp = await _groth16Http.PostAsJsonAsync("/prove", new { value, threshold });
                sw.Stop();
                double proveMs = sw.Elapsed.TotalMilliseconds;
                if (!proveResp.IsSuccessStatusCode) return (false, proveMs, 0d, 256, 0L);

                var doc = await proveResp.Content.ReadFromJsonAsync<JsonDocument>();
                var proof = doc!.RootElement.GetProperty("proof");
                var signals = doc.RootElement.GetProperty("publicSignals")
                    .EnumerateArray().Select(e => e.GetString()!).ToArray();
                long sizeJson = Encoding.UTF8.GetByteCount(proof.GetRawText());

                sw.Restart();
                var verifyResp = await _groth16Http.PostAsJsonAsync("/verify",
                    new { proof, publicSignals = signals });
                sw.Stop();
                double verifyMs = sw.Elapsed.TotalMilliseconds;

                var vDoc = await verifyResp.Content.ReadFromJsonAsync<JsonDocument>();
                bool ok = vDoc!.RootElement.GetProperty("valid").GetBoolean();
                return (ok, proveMs, verifyMs, 256, sizeJson);
            });
    }

    private delegate bool ProveAndVerifyFn(
        int value, int threshold,
        out int sizeBin, out long sizeJson,
        out double proveMs, out double verifyMs);

    private void RunBulkBenchmark(string tag, string method, ProveAndVerifyFn proveAndVerify)
    {
        var patients = LoadOrParseCachedPatients(MaxPatients());
        var (rawPath, progressPath) = BulkPaths(tag);
        int resumeFrom = LoadResumeIndex(progressPath);

        PrintBulkHeader(method, patients.Count, resumeFrom);
        if (resumeFrom == 0 && !File.Exists(rawPath))
            File.WriteAllText(rawPath, BulkCsvHeader());

        using var csv = new StreamWriter(rawPath, append: true) { AutoFlush = false };
        var totalSw = Stopwatch.StartNew();
        int proofsDone = 0;

        for (int pIdx = resumeFrom; pIdx < patients.Count; pIdx++)
        {
            var p = patients[pIdx];
            foreach (var (metric, threshold) in EnumerateApplicableMetrics(p))
            {
                int value = p.Metrics[metric];
                if (value >= threshold)
                {
                    AppendCsv(csv, method, p.PatientId, pIdx, metric, value, threshold,
                        iteration: 0, proveMs: 0, verifyMs: 0, sizeBin: 0, sizeJson: 0,
                        status: "OUT_OF_RANGE");
                    continue;
                }

                for (int iter = 0; iter < IterationsPerPatient; iter++)
                {
                    string status = "OK";
                    double proveMs = 0, verifyMs = 0;
                    int sizeBin = 0;
                    long sizeJson = 0;
                    try
                    {
                        bool ok = proveAndVerify(value, threshold,
                            out sizeBin, out sizeJson, out proveMs, out verifyMs);
                        if (!ok) status = "FAILED";
                    }
                    catch (Exception ex)
                    {
                        status = "EXCEPTION:" + ex.GetType().Name;
                        _out.WriteLine($"  ! {method} threw on {p.PatientId}/{metric}@iter{iter}: {ex.Message}");
                    }
                    if (status != "OK")
                        _out.WriteLine($"  ! {method} status={status} for {p.PatientId}/{metric}@iter{iter}");

                    AppendCsv(csv, method, p.PatientId, pIdx, metric, value, threshold,
                        iter + 1, proveMs, verifyMs, sizeBin, sizeJson, status);
                    proofsDone++;
                }
            }

            csv.Flush();
            SaveResumeIndex(progressPath, pIdx + 1);
            MaybeLogProgress(pIdx, patients.Count, proofsDone, totalSw);
        }

        csv.Flush();
        _out.WriteLine($"\n  Done. {proofsDone} proofs in {totalSw.Elapsed.TotalSeconds:F1} s.");
        _out.WriteLine($"  CSV: {rawPath}");
    }

    private async Task RunBulkBenchmarkAsync(
        string tag, string method,
        Func<int, int, Task<(bool ok, double proveMs, double verifyMs, int sizeBin, long sizeJson)>> proveAndVerify)
    {
        var patients = LoadOrParseCachedPatients(MaxPatients());
        var (rawPath, progressPath) = BulkPaths(tag);
        int resumeFrom = LoadResumeIndex(progressPath);

        PrintBulkHeader(method, patients.Count, resumeFrom);
        if (resumeFrom == 0 && !File.Exists(rawPath))
            File.WriteAllText(rawPath, BulkCsvHeader());

        using var csv = new StreamWriter(rawPath, append: true) { AutoFlush = false };
        var totalSw = Stopwatch.StartNew();
        int proofsDone = 0;

        for (int pIdx = resumeFrom; pIdx < patients.Count; pIdx++)
        {
            var p = patients[pIdx];
            foreach (var (metric, threshold) in EnumerateApplicableMetrics(p))
            {
                int value = p.Metrics[metric];
                if (value >= threshold)
                {
                    AppendCsv(csv, method, p.PatientId, pIdx, metric, value, threshold,
                        iteration: 0, proveMs: 0, verifyMs: 0, sizeBin: 0, sizeJson: 0,
                        status: "OUT_OF_RANGE");
                    continue;
                }

                for (int iter = 0; iter < IterationsPerPatient; iter++)
                {
                    string status = "OK";
                    double proveMs = 0, verifyMs = 0;
                    int sizeBin = 0;
                    long sizeJson = 0;
                    try
                    {
                        var (ok, pm, vm, sb, sj) = await proveAndVerify(value, threshold);
                        proveMs = pm; verifyMs = vm; sizeBin = sb; sizeJson = sj;
                        if (!ok) status = "FAILED";
                    }
                    catch (Exception ex)
                    {
                        status = "EXCEPTION:" + ex.GetType().Name;
                        _out.WriteLine($"  ! {method} threw on {p.PatientId}/{metric}@iter{iter}: {ex.Message}");
                    }
                    if (status != "OK")
                        _out.WriteLine($"  ! {method} status={status} for {p.PatientId}/{metric}@iter{iter}");

                    AppendCsv(csv, method, p.PatientId, pIdx, metric, value, threshold,
                        iter + 1, proveMs, verifyMs, sizeBin, sizeJson, status);
                    proofsDone++;
                }
            }

            csv.Flush();
            SaveResumeIndex(progressPath, pIdx + 1);
            MaybeLogProgress(pIdx, patients.Count, proofsDone, totalSw);
        }

        csv.Flush();
        _out.WriteLine($"\n  Done. {proofsDone} proofs in {totalSw.Elapsed.TotalSeconds:F1} s.");
        _out.WriteLine($"  CSV: {rawPath}");
    }

    private static int MaxPatients()
    {
        var env = Environment.GetEnvironmentVariable("MAX_PATIENTS");
        return int.TryParse(env, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
            ? n
            : DefaultMaxPatients;
    }

    private static IEnumerable<(string Metric, int Threshold)> EnumerateApplicableMetrics(BulkPatientRecord p)
    {

        foreach (var t in Thresholds.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (p.Metrics.ContainsKey(t.Key))
                yield return (t.Key, t.Value);
    }

    private (string raw, string progress) BulkPaths(string tag) => (
        Path.Combine(BulkRoot, $"{tag}_raw.csv"),
        Path.Combine(BulkRoot, $"{tag}_progress.json"));

    private static string BulkCsvHeader() =>
        "Method,PatientId,PatientIndex,Metric,Value,Threshold,Iteration," +
        "ProverTime_ms,VerifierTime_ms,ProofSize_binary_bytes,ProofSize_json_bytes,Status\n";

    private static void AppendCsv(StreamWriter csv,
        string method, string patientId, int patientIndex,
        string metric, int value, int threshold,
        int iteration, double proveMs, double verifyMs,
        int sizeBin, long sizeJson, string status)
    {
        csv.Write(method); csv.Write(',');
        csv.Write(patientId); csv.Write(',');
        csv.Write(patientIndex.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(metric); csv.Write(',');
        csv.Write(value.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(threshold.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(iteration.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(proveMs.ToString("F4", CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(verifyMs.ToString("F4", CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(sizeBin.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(sizeJson.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
        csv.Write(status); csv.Write('\n');
    }

    private static int LoadResumeIndex(string progressPath)
    {
        if (!File.Exists(progressPath)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(progressPath));
            return doc.RootElement.GetProperty("lastCompletedPatientIndex").GetInt32();
        }
        catch
        {
            return 0;
        }
    }

    private static void SaveResumeIndex(string progressPath, int nextPatientIndex)
    {

        var tmp = progressPath + ".tmp";
        File.WriteAllText(tmp,
            $"{{\"lastCompletedPatientIndex\":{nextPatientIndex},\"savedAt\":\"{DateTime.UtcNow:O}\"}}");
        if (File.Exists(progressPath)) File.Replace(tmp, progressPath, destinationBackupFileName: null);
        else File.Move(tmp, progressPath);
    }

    private void MaybeLogProgress(int pIdx, int total, int proofsDone, Stopwatch sw)
    {

        if (pIdx == 0 || (pIdx + 1) % 10 == 0 || pIdx == total - 1)
        {
            double rate = proofsDone / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
            _out.WriteLine(
                $"  patient {pIdx + 1,4}/{total} | proofs={proofsDone,6} | " +
                $"elapsed={sw.Elapsed.TotalSeconds,7:F1}s | {rate,6:F1} proofs/s");
        }
    }

    private void PrintBulkHeader(string method, int totalPatients, int resumeFrom)
    {
        _out.WriteLine(new string('=', 130));
        _out.WriteLine($"  BULK FHIR — {method}  (patients={totalPatients}, iters/patient={IterationsPerPatient}, " +
                       $"resuming from index {resumeFrom})");
        _out.WriteLine(new string('=', 130));
    }

    private IReadOnlyList<BulkPatientRecord> LoadOrParseCachedPatients(int maxPatients)
    {
        var cachePath = Path.Combine(CacheDir, $"patients_max{maxPatients}.json");
        if (File.Exists(cachePath))
        {
            _out.WriteLine($"  Loading cached patient list from {cachePath}");
            var cached = JsonSerializer.Deserialize<List<BulkPatientRecord>>(File.ReadAllText(cachePath));
            if (cached is { Count: > 0 }) return cached;
        }

        _out.WriteLine("  Streaming Observation NDJSON shards (one-time, ~60-90s)...");
        var sw = Stopwatch.StartNew();
        var patients = BulkFhirIngestion.LoadPatients(maxPatients);
        sw.Stop();
        _out.WriteLine($"  Parsed {patients.Count} patients in {sw.Elapsed.TotalSeconds:F1}s");

        File.WriteAllText(cachePath, JsonSerializer.Serialize(patients));
        return patients;
    }

    private static void WarmUpBaseline(ProverService prover, VerifierService verifier)
    {
        for (int i = 0; i < 3; i++) OneWarmUpRound(prover, verifier);
    }

    private static void OneWarmUpRound(ProverService prover, VerifierService verifier)
    {
        const int v = 100, t = 200;
        var (c, r) = prover.CommitValue(v);
        int vp = t - 1 - v;
        var (cp, rp) = prover.CommitValue(vp);
        var rg = prover.GenerateRangeProof(vp, rp, Bits);
        var tgt = ZkpSetup.G.Multiply(BigInteger.ValueOf(t - 1));
        var sum = c.Point.Add(cp.Point).Normalize();
        var sr = r.Add(rp).Mod(ZkpSetup.CurveParams.N);
        var eq = prover.GenerateEqualityProof(sum, tgt, sr);
        if (!verifier.VerifyRangeProof(cp, rg) || !verifier.VerifyEqualityProof(sum, tgt, eq))
            throw new InvalidOperationException("Baseline warm-up failed.");
    }

    private static void WarmUpOptimisedFullyParallel(
        Medical_ZKP.Services.Optimised.ProverService prover,
        Medical_ZKP.Services.Optimised.VerifierService verifier)
    {
        for (int i = 0; i < 3; i++)
        {
            const int v = 100, t = 200;
            var (c, r) = prover.CommitValue(v);
            int vp = t - 1 - v;
            var (cp, rp) = prover.CommitValue(vp);
            var rg = prover.GenerateRangeProofParallel(vp, rp, Bits);
            var tgt = ZkpSetup.G.Multiply(BigInteger.ValueOf(t - 1));
            var sum = c.Point.Add(cp.Point).Normalize();
            var sr = r.Add(rp).Mod(ZkpSetup.CurveParams.N);
            var eq = prover.GenerateEqualityProof(sum, tgt, sr);
            if (!verifier.VerifyRangeProofParallel(cp, rg) ||
                !verifier.VerifyEqualityProof(sum, tgt, eq))
                throw new InvalidOperationException("Optimised fully-parallel warm-up failed.");
        }
    }

    private async Task WarmUpGroth16()
    {
        for (int i = 0; i < 3; i++)
        {
            var resp = await _groth16Http.PostAsJsonAsync("/prove", new { value = 100, threshold = 200 });
            if (!resp.IsSuccessStatusCode) return;
            var doc = await resp.Content.ReadFromJsonAsync<JsonDocument>();
            var proof = doc!.RootElement.GetProperty("proof");
            var signals = doc.RootElement.GetProperty("publicSignals")
                .EnumerateArray().Select(e => e.GetString()!).ToArray();
            await _groth16Http.PostAsJsonAsync("/verify", new { proof, publicSignals = signals });
        }
    }

    private static long ComputeBaselineBinarySize(int n)
    {
        const int point = 33, scalar = 32;
        long size = n * point;
        size += n * (2 * point + 4 * scalar);
        size += 2 * (point + scalar);
        return size;
    }

    private static long ComputeOptimisedBinarySize(int n)
    {
        const int point = 33, scalar = 32;
        const int baseB = Medical_ZKP.Services.Optimised.ProverService.DefaultBase;
        int logB = (int)Math.Log2(baseB);
        int digits = (n + logB - 1) / logB;
        long size = digits * point;
        size += digits * (2 * baseB * scalar);
        size += 2 * (point + scalar);
        return size;
    }

    private async Task<bool> IsGroth16Available()
    {
        try { return (await _groth16Http.GetAsync("/health")).IsSuccessStatusCode; }
        catch { return false; }
    }
}
