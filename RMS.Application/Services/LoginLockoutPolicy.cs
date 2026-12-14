namespace RMS.Application.Services;

// Snapshot of one LoginLockouts row (no database types, so the rules can be tested on their own).
public sealed record LockoutState(
    int FailedCount,
    DateTime WindowStartUtc,
    DateTime? LockedUntilUtc,
    int LockCount,
    DateTime? LastLockUtc);

public sealed record LockoutDecision(
    LockoutState State,
    bool LockStarted,
    TimeSpan LockDuration);

// The lock rules. Pure functions of (state, now, options): no clock, no database.
public static class LoginLockoutPolicy
{
    // Seconds until the lock ends (rounded up, at least 1), or null when the account is not locked.
    public static int? RetryAfterSeconds(LockoutState? state, DateTime nowUtc)
    {
        if (state?.LockedUntilUtc is not { } until || until <= nowUtc) return null;
        return Math.Max(1, (int)Math.Ceiling((until - nowUtc).TotalSeconds));
    }

    // 1st lock = base, then doubled for each repeated lock, never more than the cap.
    public static TimeSpan LockDuration(int lockCount, LoginLockoutOptions o)
    {
        var doublings = Math.Clamp(lockCount - 1, 0, 10);
        var minutes = Math.Min((long)o.BaseLockMinutes << doublings, o.MaxLockMinutes);
        return TimeSpan.FromMinutes(minutes);
    }

    // Applies ONE failed attempt. Call only when the account is not locked: a failure that arrives while a
    // lock is active changes nothing (the lock is never extended, so an attacker cannot keep it growing).
    public static LockoutDecision RegisterFailure(LockoutState? state, DateTime nowUtc, LoginLockoutOptions o)
    {
        if (RetryAfterSeconds(state, nowUtc) != null)
            return new LockoutDecision(state!, false, TimeSpan.Zero);

        var lockCount = state?.LockCount ?? 0;
        var lastLock = state?.LastLockUtc;
        // A long quiet time since the last lock starts the lock lengths again from the base.
        if (lastLock != null && nowUtc - lastLock.Value > TimeSpan.FromHours(o.LockCountResetHours))
            lockCount = 0;

        int count;
        DateTime windowStart;
        if (state == null || state.LockedUntilUtc != null || nowUtc - state.WindowStartUtc > o.Window)
        {
            // New window: first ever failure, a lock just ended, or the old window ran out.
            count = 1;
            windowStart = nowUtc;
        }
        else
        {
            count = state.FailedCount + 1;
            windowStart = state.WindowStartUtc;
        }

        if (count < o.Threshold)
            return new LockoutDecision(
                new LockoutState(count, windowStart, null, lockCount, lastLock), false, TimeSpan.Zero);

        lockCount++;
        var duration = LockDuration(lockCount, o);
        return new LockoutDecision(
            new LockoutState(0, nowUtc, nowUtc + duration, lockCount, nowUtc), true, duration);
    }
}
