using System.Net.Http.Json;
using System.Text.Json;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public class Groth16VerifierService
{
    private readonly HttpClient _http;
    private readonly ILogger<Groth16VerifierService> _logger;

    public Groth16VerifierService(HttpClient http, ILogger<Groth16VerifierService> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<bool> VerifyAsync(JsonElement proof, string[] publicSignals)
    {
        _logger.LogInformation("Groth16 verify request – {Signals} public signals",
            publicSignals.Length);

        var payload = new SnarkjsVerifyRequest
        {
            Proof = proof,
            PublicSignals = publicSignals
        };

        var response = await _http.PostAsJsonAsync("/verify", payload);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            _logger.LogError("snarkjs /verify failed ({Status}): {Body}",
                response.StatusCode, body);
            throw new InvalidOperationException(
                $"Groth16 verify failed ({response.StatusCode}): {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<SnarkjsVerifyResponse>()
                     ?? throw new InvalidOperationException("Empty response from snarkjs /verify");

        _logger.LogInformation("Groth16 verification result: {Valid}", result.Valid);

        return result.Valid;
    }
}
