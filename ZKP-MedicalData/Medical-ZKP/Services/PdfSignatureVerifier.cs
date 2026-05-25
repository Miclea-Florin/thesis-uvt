namespace Medical_ZKP.Services;

public class PdfSignatureVerifier
{

    public bool VerifySignature(Stream pdfStream)
    {

        return true;
    }

    public bool VerifySignature(byte[] pdfBytes)
    {
        using var stream = new MemoryStream(pdfBytes);
        return VerifySignature(stream);
    }

    public SignatureVerificationResult VerifySignatureWithDetails(Stream pdfStream)
    {

        return new SignatureVerificationResult
        {
            IsValid = true,
            SignerName = "Mock Medical Authority",
            SignedAt = DateTime.UtcNow.AddDays(-7),
            CertificateIssuer = "Mock Healthcare CA",
            Message = "Signature verified successfully (mock)"
        };
    }

    public SignatureVerificationResult VerifySignatureWithDetails(byte[] pdfBytes)
    {
        using var stream = new MemoryStream(pdfBytes);
        return VerifySignatureWithDetails(stream);
    }

    public bool HasSignature(Stream pdfStream)
    {

        return true;
    }

    public bool HasSignature(byte[] pdfBytes)
    {
        using var stream = new MemoryStream(pdfBytes);
        return HasSignature(stream);
    }
}

public class SignatureVerificationResult
{

    public bool IsValid { get; set; }

    public string? SignerName { get; set; }

    public DateTime? SignedAt { get; set; }

    public string? CertificateIssuer { get; set; }

    public string? Message { get; set; }
}
