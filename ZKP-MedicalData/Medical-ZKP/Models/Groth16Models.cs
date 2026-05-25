using System.Text.Json;
using System.Text.Json.Serialization;

namespace Medical_ZKP.Models;

public record Groth16ProveRequest(int Value, int Threshold);

public record Groth16ProveResponse(
    JsonElement Proof,
    string[] PublicSignals,
    int Threshold
);

public record Groth16VerifyRequest(
    JsonElement Proof,
    string[] PublicSignals,
    int Threshold
);

public record Groth16VerifyResponse(bool IsValid, string Message, int Threshold);

public class SnarkjsProveResponse
{
    [JsonPropertyName("proof")]
    public JsonElement Proof { get; set; }

    [JsonPropertyName("publicSignals")]
    public string[] PublicSignals { get; set; } = Array.Empty<string>();
}

public class SnarkjsVerifyRequest
{
    [JsonPropertyName("proof")]
    public JsonElement Proof { get; set; }

    [JsonPropertyName("publicSignals")]
    public string[] PublicSignals { get; set; } = Array.Empty<string>();
}

public class SnarkjsVerifyResponse
{
    [JsonPropertyName("valid")]
    public bool Valid { get; set; }
}
