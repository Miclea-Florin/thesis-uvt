using System.Net.Http.Json;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public class Groth16ProverService
{
    private readonly HttpClient _http;
    private readonly ILogger<Groth16ProverService> _logger;

    public Groth16ProverService(HttpClient http, ILogger<Groth16ProverService> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<SnarkjsProveResponse> ProveAsync(int value, int threshold)
    {
        _logger.LogInformation("Groth16 prove request – value={Value}, threshold={Threshold}",
            value, threshold);

        var payload = new { value, threshold };

        var response = await _http.PostAsJsonAsync("/prove", payload);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            _logger.LogError("snarkjs /prove failed ({Status}): {Body}",
                response.StatusCode, body);
            throw new InvalidOperationException(
                $"Groth16 prove failed ({response.StatusCode}): {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<SnarkjsProveResponse>()
                     ?? throw new InvalidOperationException("Empty response from snarkjs /prove");

        _logger.LogInformation("Groth16 proof generated – {Signals} public signals",
            result.PublicSignals.Length);

        return result;
    }
}
