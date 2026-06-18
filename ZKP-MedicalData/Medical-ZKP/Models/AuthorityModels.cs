namespace Medical_ZKP.Models;

public class TrustedAuthority
{
    public string AuthorityId { get; set; } = string.Empty;

    public string PublicKeyB64 { get; set; } = string.Empty;

    public string Fingerprint { get; set; } = string.Empty;
}

public record TrustAuthorityRequest(string AuthorityId, string PublicKeyB64);
