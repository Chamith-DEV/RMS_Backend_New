using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using RMS.Application.Interfaces;

namespace RMS.Application.Services;

// Loads the key pair once (restart the API after changing the files) and signs for QZ Tray.
// Anything wrong with the files makes signing "not configured" for BOTH the certificate and the
// signature, so a terminal is never given a certificate that cannot be signed for. Nothing here
// throws during loading: a bad setup must never stop the API.
public sealed partial class QzSigningService : IQzSigningService, IDisposable
{
    // QZ Tray sends the SHA-256 of the call as 64 hex characters. \z, not $: "$" would also
    // accept a trailing newline.
    [GeneratedRegex(@"\A[0-9a-fA-F]{64}\z")]
    private static partial Regex ToSignPattern();

    private readonly TimeProvider _time;
    private readonly object _signLock = new();
    private readonly RSA? _privateKey;
    private readonly string? _certificatePem;
    private readonly DateTimeOffset _notBefore;
    private readonly DateTimeOffset _notAfter;
    private readonly string? _loadProblem;

    // appFolders: folders the API itself lives in; key files inside them are refused.
    public QzSigningService(QzSigningOptions options, IEnumerable<string> appFolders, TimeProvider time)
    {
        _time = time;

        var folders = appFolders.ToArray();
        _loadProblem =
            CheckPath(options.CertificatePath, QzSigningOptions.CertificatePathKey, folders)
            ?? CheckPath(options.PrivateKeyPath, QzSigningOptions.PrivateKeyPathKey, folders);
        if (_loadProblem != null) return;

        RSA? key = null;
        // Names the setting being worked on, so an error can be reported without its details
        // (exception texts can contain paths).
        var step = QzSigningOptions.CertificatePathKey;
        try
        {
            using var certificate = X509Certificate2.CreateFromPem(File.ReadAllText(options.CertificatePath));
            using var publicKey = certificate.GetRSAPublicKey();
            if (publicKey == null)
            {
                _loadProblem = $"{step} is not an RSA certificate.";
                return;
            }

            step = QzSigningOptions.PrivateKeyPathKey;
            key = RSA.Create();
            key.ImportFromPem(File.ReadAllText(options.PrivateKeyPath));

            var probe = Encoding.ASCII.GetBytes("qz-signing-key-check");
            var signature = key.SignData(probe, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1);
            if (!publicKey.VerifyData(probe, signature, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))
            {
                _loadProblem = $"{QzSigningOptions.PrivateKeyPathKey} does not match the certificate.";
                return;
            }

            // Exported from the parsed certificate, NEVER the file text: a file that also holds the
            // private key must not reach the browser.
            _certificatePem = certificate.ExportCertificatePem();
            _notBefore = new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero);
            _notAfter = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero);
            _privateKey = key;
        }
        catch (Exception)
        {
            _loadProblem = $"The file named by {step} cannot be read or is not a usable unencrypted PEM file.";
        }
        finally
        {
            if (_privateKey == null) key?.Dispose();
        }
    }

    public static bool IsValidToSign(string? toSign) => toSign != null && ToSignPattern().IsMatch(toSign);

    public string? Problem
    {
        get
        {
            if (_loadProblem != null) return _loadProblem;

            // Checked on every use: the certificate can expire while the API is running.
            var now = _time.GetUtcNow();
            if (now > _notAfter) return $"The certificate in {QzSigningOptions.CertificatePathKey} has expired.";
            if (now < _notBefore) return $"The certificate in {QzSigningOptions.CertificatePathKey} is not valid yet.";
            return null;
        }
    }

    public string? GetCertificatePem() => Problem == null ? _certificatePem : null;

    public string? Sign(string toSign)
    {
        if (!IsValidToSign(toSign))
            throw new ArgumentException("Expected 64 hexadecimal characters.", nameof(toSign));
        if (Problem != null) return null;

        // The string is signed as received: QZ Tray verifies against these exact bytes.
        var data = Encoding.ASCII.GetBytes(toSign);

        // RSA instances are not documented as thread-safe; one signature takes about a millisecond.
        lock (_signLock)
            return Convert.ToBase64String(
                _privateKey!.SignData(data, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1));
    }

    public void Dispose() => _privateKey?.Dispose();

    private static string? CheckPath(string path, string key, string[] appFolders)
    {
        if (string.IsNullOrWhiteSpace(path)) return $"{key} is not set.";

        try
        {
            if (!Path.IsPathFullyQualified(path)) return $"{key} must be a full path.";

            var file = new FileInfo(Path.GetFullPath(path));
            if (!file.Exists) return $"The file named by {key} was not found.";

            // A link outside the forbidden folders must not smuggle in a file inside them.
            var target = file.ResolveLinkTarget(returnFinalTarget: true)?.FullName;

            foreach (var candidate in new[] { file.FullName, target })
            {
                if (candidate == null) continue;
                if (appFolders.Any(folder => IsInside(candidate, folder)))
                    return $"{key} points inside the application folder. Keep key files outside it.";
                if (IsInsideRepository(candidate))
                    return $"{key} points inside a source repository (a folder tree containing .git).";
            }

            return null;
        }
        catch (Exception)
        {
            return $"{key} is not a usable path.";
        }
    }

    private static bool IsInside(string file, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return file.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInsideRepository(string file)
    {
        for (var folder = new FileInfo(file).Directory; folder != null; folder = folder.Parent)
        {
            // .git is a folder in a normal clone and a file in a worktree or submodule.
            var git = Path.Combine(folder.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git)) return true;
        }
        return false;
    }
}
