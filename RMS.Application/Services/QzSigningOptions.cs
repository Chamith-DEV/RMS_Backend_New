using Microsoft.Extensions.Configuration;

namespace RMS.Application.Services;

// Settings under "QzSigning:" (environment variables QzSigning__CertificatePath and
// QzSigning__PrivateKeyPath). Both are full paths to PEM files kept OUTSIDE the application folder
// and outside any source folder. Optional: without them QZ Tray works anonymously (with prompts).
public sealed class QzSigningOptions
{
    public const string CertificatePathKey = "QzSigning:CertificatePath";
    public const string PrivateKeyPathKey = "QzSigning:PrivateKeyPath";

    public string CertificatePath { get; init; } = string.Empty;
    public string PrivateKeyPath { get; init; } = string.Empty;

    public static QzSigningOptions Load(IConfiguration config) => new()
    {
        CertificatePath = config[CertificatePathKey]?.Trim() ?? string.Empty,
        PrivateKeyPath = config[PrivateKeyPathKey]?.Trim() ?? string.Empty
    };
}
