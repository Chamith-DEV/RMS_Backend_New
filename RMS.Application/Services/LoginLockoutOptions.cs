using Microsoft.Extensions.Configuration;

namespace RMS.Application.Services;

// Settings under "LoginLockout:" (environment variables LoginLockout__Threshold etc.). All optional.
public sealed class LoginLockoutOptions
{
    public bool Enabled { get; init; } = true;
    public int Threshold { get; init; } = 5;                 // failures that start a lock
    public int WindowMinutes { get; init; } = 10;            // ... within this many minutes
    public int BaseLockMinutes { get; init; } = 5;           // first lock; doubles for each repeated lock
    public int MaxLockMinutes { get; init; } = 30;           // cap
    public int LockCountResetHours { get; init; } = 24;      // quiet time after which the lock length starts again
    public int CleanupAfterHours { get; init; } = 24;       // idle rows older than this are deleted

    public TimeSpan Window => TimeSpan.FromMinutes(WindowMinutes);

    // Reads and validates the section. Problem texts name the KEY only, never a value.
    public static LoginLockoutOptions Load(IConfiguration config, out List<string> problemList)
    {
        var problems = new List<string>();
        problemList = problems;
        var section = config.GetSection("LoginLockout");
        var d = new LoginLockoutOptions();

        bool enabled = d.Enabled;
        var rawEnabled = section["Enabled"];
        if (!string.IsNullOrWhiteSpace(rawEnabled) && !bool.TryParse(rawEnabled, out enabled))
            problems.Add("LoginLockout:Enabled must be true or false.");

        int Read(string key, int fallback, int min, int max)
        {
            var raw = section[key];
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (!int.TryParse(raw, out var v) || v < min || v > max)
            {
                problems.Add($"LoginLockout:{key} must be a whole number from {min} to {max}.");
                return fallback;
            }
            return v;
        }

        var threshold = Read("Threshold", d.Threshold, 3, 20);
        var window = Read("WindowMinutes", d.WindowMinutes, 1, 60);
        var baseLock = Read("BaseLockMinutes", d.BaseLockMinutes, 1, 60);
        var maxLock = Read("MaxLockMinutes", d.MaxLockMinutes, 1, 240);
        var reset = Read("LockCountResetHours", d.LockCountResetHours, 1, 168);
        var cleanup = Read("CleanupAfterHours", d.CleanupAfterHours, 1, 720);

        if (maxLock < baseLock)
            problems.Add("LoginLockout:MaxLockMinutes must not be smaller than LoginLockout:BaseLockMinutes.");

        return new LoginLockoutOptions
        {
            Enabled = enabled,
            Threshold = threshold,
            WindowMinutes = window,
            BaseLockMinutes = baseLock,
            MaxLockMinutes = Math.Max(maxLock, baseLock),
            LockCountResetHours = reset,
            CleanupAfterHours = cleanup
        };
    }
}
