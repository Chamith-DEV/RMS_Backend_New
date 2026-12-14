using System.Security.Cryptography;
using System.Text;
using RMS.Application.Interfaces;
using RMS.Application.Services;

namespace RMS.API;

// Fails fast, outside Development, when the configuration cannot be trusted.
// Messages name the configuration KEY only and never contain a value.
public static class StartupConfigValidator
{
    public const int MinJwtKeyBytes = 32;

    // SHA-256 (hex) of JWT signing keys that were committed to the repository and pushed, so they
    // must be treated as public. Outside Development the app refuses to start with any of them.
    // Only the hash is stored here, never the key. Add a hash when another key is ever leaked.
    private static readonly HashSet<string> CompromisedJwtKeySha256 = new(StringComparer.OrdinalIgnoreCase)
    {
        "d7639117a91d44239f3dfd9d9a43382a6369879019db87505a3c38ee85db0ced"
    };

    // A real signing key is random. These words only appear in sample / placeholder keys.
    private static readonly string[] PlaceholderWords =
    {
        "changeme", "change-me", "change_me", "placeholder", "your-secret", "yoursecret", "your_secret",
        "your-key", "yourkey", "secretkey", "secret-key", "secret_key", "replace", "example", "sample",
        "dev-only", "devonly", "dev_only", "development", "default", "todo", "xxxx", "password",
        "12345678", "keyhere", "key-here", "key_here", "insert", "enter-"
    };

    // Throws InvalidOperationException listing every problem (key names only).
    public static void EnsureValid(IConfiguration config, IHostEnvironment env)
    {
        // Lockout settings are checked in every environment: a typo must not silently weaken the lockout.
        LoginLockoutOptions.Load(config, out var lockoutProblems);
        if (lockoutProblems.Count > 0)
            throw new InvalidOperationException(
                "Invalid configuration: " + string.Join(" ", lockoutProblems.Distinct()));

        if (env.IsDevelopment()) return;

        var problems = new List<string>();

        var jwtKey = config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey))
        {
            problems.Add("Jwt:Key is missing.");
        }
        else
        {
            if (Encoding.UTF8.GetByteCount(jwtKey) < MinJwtKeyBytes)
                problems.Add($"Jwt:Key is shorter than {MinJwtKeyBytes} bytes.");
            if (IsCompromised(jwtKey))
                problems.Add("Jwt:Key is a known compromised key. Configure a new one.");
            if (LooksLikePlaceholder(jwtKey))
                problems.Add("Jwt:Key looks like a placeholder or sample value.");
        }

        if (string.IsNullOrWhiteSpace(config["Jwt:Issuer"]))
            problems.Add("Jwt:Issuer is missing.");
        if (string.IsNullOrWhiteSpace(config["Jwt:Audience"]))
            problems.Add("Jwt:Audience is missing.");
        if (string.IsNullOrWhiteSpace(config.GetConnectionString("DefaultConnection")))
            problems.Add("ConnectionStrings:DefaultConnection is missing.");

        foreach (var origin in config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
        {
            if (TryNormaliseOrigin(origin) == null)
                problems.Add("Cors:AllowedOrigins contains an entry that is not a valid origin " +
                             "(expected scheme://host[:port], no path, no wildcard).");
        }

        if (problems.Count > 0)
            throw new InvalidOperationException(
                "Invalid configuration: " + string.Join(" ", problems.Distinct()));
    }

    // QZ Tray signing is optional: say why it is off, never stop the app. Logged in every
    // environment. The problem text names configuration keys only.
    public static void LogQzSigningWarning(IQzSigningService signing, ILogger logger)
    {
        if (signing.Problem is { } problem)
            logger.LogWarning(
                "QZ Tray signing is off, so printing keeps showing the QZ Tray permission prompts. {Problem}",
                problem);
    }

    // Warnings that must not stop the app. No values are logged.
    public static void LogWarnings(IConfiguration config, IHostEnvironment env, ILogger logger)
    {
        if (env.IsDevelopment()) return;

        if (!LoginLockoutOptions.Load(config, out _).Enabled)
            logger.LogWarning(
                "LoginLockout:Enabled is false, so repeated failed sign-ins for one username are NOT locked. " +
                "Use this only to recover a locked-out sole Admin, then turn it back on.");

        var hosts = config["AllowedHosts"];
        if (string.IsNullOrWhiteSpace(hosts) || hosts.Trim() == "*")
            logger.LogWarning(
                "AllowedHosts is empty or '*', so any Host header is accepted. " +
                "Set AllowedHosts to the real host name(s) of this installation.");

        if (GetAllowedOrigins(config, env).Length == 0)
            logger.LogWarning(
                "Cors:AllowedOrigins is empty, so browsers on other origins cannot call this API. " +
                "Set Cors:AllowedOrigins if a web frontend is served from a different origin.");
    }

    // Origins the CORS policy accepts: configured ones (normalised); localhost:3000 only in Development.
    public static string[] GetAllowedOrigins(IConfiguration config, IHostEnvironment env)
    {
        var origins = new List<string>();
        if (env.IsDevelopment()) origins.Add("http://localhost:3000");

        foreach (var raw in config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
        {
            var normalised = TryNormaliseOrigin(raw);
            if (normalised != null) origins.Add(normalised);
        }

        return origins.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // "https://app.example.com:8443" or "https://app.example.com/" -> normalised origin; otherwise null.
    public static string? TryNormaliseOrigin(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('*')) return null;

        var trimmed = raw.Trim();
        if (trimmed.EndsWith('/')) trimmed = trimmed[..^1];

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (uri.PathAndQuery != "/" || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
            return null;

        return uri.GetLeftPart(UriPartial.Authority);
    }

    public static bool IsCompromised(string jwtKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jwtKey)));
        return CompromisedJwtKeySha256.Contains(hash);
    }

    public static bool LooksLikePlaceholder(string jwtKey)
    {
        var lower = jwtKey.ToLowerInvariant();
        if (PlaceholderWords.Any(lower.Contains)) return true;
        // A key made of very few distinct characters is not random.
        return jwtKey.Distinct().Count() < 8;
    }
}
