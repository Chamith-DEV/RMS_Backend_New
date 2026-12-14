namespace RMS.Application.Interfaces;

public sealed record LockoutCheck(int? RetryAfterSeconds, bool RowExists);

public sealed record LockoutOutcome(
    bool Locked, int FailedCount, int LockCount, TimeSpan LockDuration, DateTime? LockedUntilUtc);

// Per-username failed-sign-in counter and temporary lock (table LoginLockouts).
public interface ILoginLockoutService
{
    bool Enabled { get; }

    // The key of a username is LoginLockoutService.Key(username): trimmed, lower-cased, cut to 50 characters.

    // Read-only, one primary-key lookup. Never throws: on a database problem it logs and reports "not locked"
    // so that a counter problem cannot stop every member of staff from signing in.
    Task<LockoutCheck> CheckAsync(string? username);

    // Counts one failed attempt (call only when CheckAsync said "not locked"). Never throws.
    Task<LockoutOutcome> RegisterFailureAsync(string? username);

    // Deletes the row (successful sign-in, password reset, reactivation, Admin unlock).
    // Returns true when an ACTIVE lock was removed. Throws on a database error.
    Task<bool> ClearAsync(string? username);
}
