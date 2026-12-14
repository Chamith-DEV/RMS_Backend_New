namespace RMS.Domain.DEntities
{
    // Failed-sign-in counter and temporary lock for ONE username (trimmed, lower-cased, at most 50
    // characters). Rows exist for unknown usernames too, so an attacker cannot tell which usernames are real.
    // Holds no password data. Rows are deleted on a successful sign-in, an Admin unlock, a password reset,
    // and when they have been idle for a day.
    public class LoginLockout
    {
        public const int MaxKeyLength = 50;

        public string UsernameKey { get; set; } = string.Empty;

        // Failures counted in the current window (reset to 0 when a lock starts).
        public int FailedCount { get; set; }
        public DateTime WindowStartUtc { get; set; }

        // Null or in the past = not locked.
        public DateTime? LockedUntilUtc { get; set; }

        // How many locks in a row (drives the growing lock length); reset after a quiet period.
        public int LockCount { get; set; }
        public DateTime? LastLockUtc { get; set; }

        public DateTime LastFailureUtc { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    }
}
