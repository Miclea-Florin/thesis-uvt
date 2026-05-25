using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace Medical_ZKP.Tests;

public sealed class BenchmarkCsvCollector : IDisposable
{
    private readonly StringBuilder _summary = new();
    private readonly StringBuilder _raw = new();

    public BenchmarkCsvCollector()
    {
        _summary.AppendLine(
            "Method,BitLength,Threshold,Value,Valid," +
            "ProverMean_ms,ProverStdDev_ms,ProverMin_ms,ProverMax_ms," +
            "VerifierMean_ms,VerifierStdDev_ms,VerifierMin_ms,VerifierMax_ms," +
            "ProofSize_binary_bytes,ProofSize_json_bytes,MemoryDelta_MB");

        _raw.AppendLine("Method,BitLength,Threshold,Value,Phase,Iteration,Time_ms");
    }

    public void AddSummaryRow(
        string method, int bits, int threshold, int value, bool valid,
        double pMean, double pStd, double pMin, double pMax,
        double vMean, double vStd, double vMin, double vMax,
        long sizeBin, long sizeJson, double memMB)
    {
        lock (_summary)
        {
            _summary.AppendLine(string.Join(",",
                method, bits, threshold, value, valid,
                pMean.ToString("F4"), pStd.ToString("F4"), pMin.ToString("F4"), pMax.ToString("F4"),
                vMean.ToString("F4"), vStd.ToString("F4"), vMin.ToString("F4"), vMax.ToString("F4"),
                sizeBin, sizeJson, memMB.ToString("F4")));
        }
    }

    public void AddRawRows(string method, int bits, int threshold, int value,
        double[] proverMs, double[] verifierMs)
    {
        lock (_raw)
        {
            for (int i = 0; i < proverMs.Length; i++)
                _raw.AppendLine($"{method},{bits},{threshold},{value},Prover,{i + 1},{proverMs[i]:F4}");
            for (int i = 0; i < verifierMs.Length; i++)
                _raw.AppendLine($"{method},{bits},{threshold},{value},Verifier,{i + 1},{verifierMs[i]:F4}");
        }
    }

    public void Dispose()
    {
        var dir = BenchmarkRunFolder.Path;
        File.WriteAllText(Path.Combine(dir, "benchmark_summary.csv"), _summary.ToString());
        File.WriteAllText(Path.Combine(dir, "benchmark_raw.csv"), _raw.ToString());
    }
}

public class ExperimentalBenchmarks : IClassFixture<BenchmarkCsvCollector>, IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly BenchmarkCsvCollector _csv;
    private readonly HttpClient _groth16Http;
    private const int Iterations = 30;

    public ExperimentalBenchmarks(ITestOutputHelper output, BenchmarkCsvCollector csv)
    {
        _out = output;
        _csv = csv;
        _groth16Http = new HttpClient
        {
            BaseAddress = new Uri("http://localhost:3001"),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public void Dispose() => _groth16Http.Dispose();

    private static readonly (int T, int X)[] G16ValidConfigs =
    {
        (  500,   350),
        (  500,   499),
        (60000, 40000),
    };

    private static readonly (int bits, int T, int X)[] BaselineConfigs =
    {

        (16,    500,    350),
        (16,    500,    499),
        (16,  60000,  40000),

        (32,    500,    350),
        (32, 100000,  75000),
        (32,2000000,1500000),

        (64,    500,    350),
        (64, 100000,  75000),
        (64,2000000,1500000),
    };

    [Fact]
    public async Task Benchmark_Groth16_AllConfigurations()
    {
        if (!await IsGroth16Available())
        {
            _out.WriteLine("SKIP: Groth16 sidecar not reachable at localhost:3001. " +
                           "Start it with: cd groth16-service && npm start");
            return;
        }

        PrintHeader("GROTH16 BENCHMARK RESULTS (16-bit circuit)");

        foreach (var (T, X) in G16ValidConfigs)
        {
            var result = await RunGroth16Benchmark(T, X);
            RecordAndPrint("Groth16", 16, T, X, true, result);
        }

        PrintFooter();
    }

    [Fact]
    public void Benchmark_Baseline_AllConfigurations()
    {
        PrintHeader("BASELINE BENCHMARK RESULTS (no ZKP, plain comparison)");

        foreach (var (bits, T, X) in BaselineConfigs)
        {
            var result = RunBaselineBenchmark(T, X);
            RecordAndPrint("Baseline", bits, T, X, true, result);
        }

        PrintFooter();
    }

    [Fact]
    public async Task Soundness_Groth16_InvalidCases()
    {
        if (!await IsGroth16Available())
        {
            _out.WriteLine("SKIP: Groth16 sidecar not reachable.");
            return;
        }

        _out.WriteLine("=== SOUNDNESS: Groth16 — invalid inputs & tampered proofs ===\n");

        var badResp = await _groth16Http.PostAsJsonAsync("/prove",
            new { value = 600, threshold = 500 });
        Assert.False(badResp.IsSuccessStatusCode,
            "Groth16 prove should reject value >= threshold");
        _out.WriteLine("  value=600 >= T=500  =>  HTTP " + (int)badResp.StatusCode + " REJECTED (OK)");

        var goodResp = await _groth16Http.PostAsJsonAsync("/prove",
            new { value = 350, threshold = 500 });
        Assert.True(goodResp.IsSuccessStatusCode);
        var doc = await goodResp.Content.ReadFromJsonAsync<JsonDocument>();
        var proof = doc!.RootElement.GetProperty("proof");

        var tamperedSignals = new[] { "1", "9999" };
        var verifyResp = await _groth16Http.PostAsJsonAsync("/verify",
            new { proof, publicSignals = tamperedSignals });

        bool accepted;
        if (!verifyResp.IsSuccessStatusCode)
        {

            accepted = false;
        }
        else
        {
            var verifyDoc = await verifyResp.Content.ReadFromJsonAsync<JsonDocument>();
            accepted = verifyDoc!.RootElement.GetProperty("valid").GetBoolean();
        }

        Assert.False(accepted, "Groth16 should reject tampered public signals");
        _out.WriteLine("  tampered publicSignals  =>  " +
            (verifyResp.IsSuccessStatusCode ? $"valid={accepted}" : $"HTTP {(int)verifyResp.StatusCode}") +
            " REJECTED (OK)");

        _out.WriteLine("\nAll invalid Groth16 cases correctly rejected.");
    }

    private record BenchmarkResult(
        double[] ProverMs,
        double[] VerifierMs,
        long ProofSizeBinary,
        long ProofSizeJson,
        long PeakMemoryDelta);

    private async Task<BenchmarkResult> RunGroth16Benchmark(int threshold, int value)
    {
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
                $"Groth16 prove failed: {await proveResp.Content.ReadAsStringAsync()}");

            var doc = await proveResp.Content.ReadFromJsonAsync<JsonDocument>();
            var proof = doc!.RootElement.GetProperty("proof");
            var signals = doc.RootElement.GetProperty("publicSignals")
                .EnumerateArray().Select(e => e.GetString()!).ToArray();

            if (i == 0)
            {

                sizeJson = Encoding.UTF8.GetByteCount(proof.GetRawText());
            }

            sw.Restart();
            var verifyResp = await _groth16Http.PostAsJsonAsync("/verify",
                new { proof, publicSignals = signals });
            sw.Stop();
            verifierMs[i] = sw.Elapsed.TotalMilliseconds;

            var vDoc = await verifyResp.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.True(vDoc!.RootElement.GetProperty("valid").GetBoolean(),
                $"Groth16 verification failed at iteration {i}");
        }

        const long groth16BinarySize = 256;

        return new BenchmarkResult(proverMs, verifierMs, groth16BinarySize, sizeJson, 0);
    }

    private BenchmarkResult RunBaselineBenchmark(int threshold, int value)
    {
        var proverMs = new double[Iterations];
        var verifierMs = new double[Iterations];

        for (int i = 0; i < Iterations; i++)
        {

            var sw = Stopwatch.StartNew();
            byte[] payload = BitConverter.GetBytes(value);
            byte[] thresholdBytes = BitConverter.GetBytes(threshold);
            sw.Stop();
            proverMs[i] = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            int decodedValue = BitConverter.ToInt32(payload, 0);
            int decodedThreshold = BitConverter.ToInt32(thresholdBytes, 0);
            bool result = decodedValue < decodedThreshold;
            sw.Stop();
            verifierMs[i] = sw.Elapsed.TotalMilliseconds;

            Assert.True(result);
        }

        return new BenchmarkResult(proverMs, verifierMs,
            sizeof(int) + sizeof(int), sizeof(int) + sizeof(int), 0);
    }

    private void RecordAndPrint(
        string method, int bits, int threshold, int value, bool valid,
        BenchmarkResult r)
    {
        var pMean = r.ProverMs.Average();
        var pStd = StdDev(r.ProverMs);
        var vMean = r.VerifierMs.Average();
        var vStd = StdDev(r.VerifierMs);
        var memMB = r.PeakMemoryDelta / (1024.0 * 1024.0);

        _out.WriteLine(
            $"  {bits,4}-bit | T={threshold,9} | X={value,9} | " +
            $"Prover: {pMean,9:F3} ± {pStd,7:F3} ms | " +
            $"Verifier: {vMean,9:F3} ± {vStd,7:F3} ms | " +
            $"Size(bin): {r.ProofSizeBinary,6} B | " +
            $"Size(json): {r.ProofSizeJson,7} B | " +
            $"Mem: {memMB:F2} MB");

        _csv.AddSummaryRow(method, bits, threshold, value, valid,
            pMean, pStd, r.ProverMs.Min(), r.ProverMs.Max(),
            vMean, vStd, r.VerifierMs.Min(), r.VerifierMs.Max(),
            r.ProofSizeBinary, r.ProofSizeJson, memMB);

        _csv.AddRawRows(method, bits, threshold, value, r.ProverMs, r.VerifierMs);
    }

    private void PrintHeader(string title)
    {
        _out.WriteLine(new string('=', 120));
        _out.WriteLine($"  {title}   ({Iterations} iterations per configuration)");
        _out.WriteLine(new string('=', 120));
    }

    private void PrintFooter()
    {
        _out.WriteLine(new string('=', 120));
        _out.WriteLine("");
    }

    private static double Variance(double[] v)
    {
        if (v.Length < 2) return 0;
        double m = v.Average();
        return v.Sum(x => (x - m) * (x - m)) / (v.Length - 1);
    }

    private static double StdDev(double[] v) => Math.Sqrt(Variance(v));

    private async Task<bool> IsGroth16Available()
    {
        try
        {
            var resp = await _groth16Http.GetAsync("/health");
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}
