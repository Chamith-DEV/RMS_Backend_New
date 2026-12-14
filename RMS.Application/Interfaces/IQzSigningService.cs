namespace RMS.Application.Interfaces;

// QZ Tray message signing. The private key never leaves the implementation.
public interface IQzSigningService
{
    // Why signing is unusable (configuration key names only, never a path or file content),
    // or null when it is usable right now.
    string? Problem { get; }

    // The public certificate as PEM, or null when signing is unusable.
    string? GetCertificatePem();

    // Base64 RSA/SHA-512 signature of the 64 hex characters QZ Tray sends, or null when signing
    // is unusable. Throws ArgumentException for any other input.
    string? Sign(string toSign);
}
