using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.Services;

namespace RMS.Tests.Security;

// Pure rule tests (no database, no real clock). Reused from the earlier scratch project, trimmed and renamed
// to Method_Condition_ExpectedResult.
public class LoginLockoutPolicyTests
{
    private static readonly DateTime T0 = new(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);
    private static readonly LoginLockoutOptions Defaults = new();   // 5 in 10 min; locks 5/10/20/30

    private static LockoutDecision Fail(LockoutState? s, DateTime at, LoginLockoutOptions? o = null) =>
        LoginLockoutPolicy.RegisterFailure(s, at, o ?? Defaults);

    // n failures one second apart starting at `start`; returns the last decision.
    private static LockoutDecision FailTimes(LockoutState? s, DateTime start, int n, LoginLockoutOptions? o = null)
    {
        LockoutDecision? d = null;
        for (var i = 0; i < n; i++)
        {
            d = Fail(s, start.AddSeconds(i), o);
            s = d.State;
        }
        return d!;
    }

    // ---- threshold and window -------------------------------------------------------------

    [Fact]
    public void RegisterFailure_FourFailures_DoNotLockAndTheFifthLocksForFiveMinutes()
    {
        var four = FailTimes(null, T0, 4);
        Assert.False(four.LockStarted);
        Assert.Equal(4, four.State.FailedCount);
        Assert.Null(four.State.LockedUntilUtc);

        var fifthAt = T0.AddSeconds(4);
        var fifth = Fail(four.State, fifthAt);
        Assert.True(fifth.LockStarted);
        Assert.Equal(TimeSpan.FromMinutes(5), fifth.LockDuration);
        Assert.Equal(fifthAt.AddMinutes(5), fifth.State.LockedUntilUtc);
        Assert.Equal(1, fifth.State.LockCount);
        Assert.Equal(0, fifth.State.FailedCount);
    }

    [Fact]
    public void RegisterFailure_FailuresSpreadOverMoreThanTheWindow_DoNotAddUp()
    {
        var first = FailTimes(null, T0, 4);
        var late = Fail(first.State, T0.AddMinutes(10).AddSeconds(1));
        Assert.False(late.LockStarted);
        Assert.Equal(1, late.State.FailedCount);
    }

    [Fact]
    public void RegisterFailure_FifthFailureExactlyAtTheEndOfTheWindow_StillLocks()
    {
        var first = FailTimes(null, T0, 4);
        Assert.True(Fail(first.State, T0.AddMinutes(10)).LockStarted);
    }

    // ---- lock length: 5 / 10 / 20 / 30 and the cap ------------------------------------------

    [Fact]
    public void LockDuration_RepeatedLocks_DoubleThenStopAtTheCap()
    {
        // lock count -> minutes; the 4th would be 40 (capped to 30); 50 must not overflow.
        foreach (var (lockCount, minutes) in new[] { (1, 5), (2, 10), (3, 20), (4, 30), (50, 30) })
            Assert.Equal(TimeSpan.FromMinutes(minutes), LoginLockoutPolicy.LockDuration(lockCount, Defaults));
    }

    [Fact]
    public void RegisterFailure_RepeatedLocksInARow_LastFiveTenTwentyThirtyThirtyMinutes()
    {
        var expected = new[] { 5, 10, 20, 30, 30 };
        LockoutState? state = null;
        var now = T0;
        foreach (var minutes in expected)
        {
            var d = FailTimes(state, now, 5);
            Assert.True(d.LockStarted);
            Assert.Equal(TimeSpan.FromMinutes(minutes), d.LockDuration);
            state = d.State;
            now = state.LockedUntilUtc!.Value.AddSeconds(1);
        }
    }

    // ---- lock count reset after 24 quiet hours ----------------------------------------------

    [Fact]
    public void RegisterFailure_MoreThan24HoursAfterTheLastLock_LockLengthStartsAgainAtFiveMinutes()
    {
        var state = new LockoutState(4, T0.AddHours(24).AddMinutes(-1), null, 3, T0);

        var d = Fail(state, T0.AddHours(24).AddSeconds(1));
        Assert.True(d.LockStarted);
        Assert.Equal(1, d.State.LockCount);
        Assert.Equal(TimeSpan.FromMinutes(5), d.LockDuration);
    }

    [Fact]
    public void RegisterFailure_ExactlyTwentyFourHoursAfterTheLastLock_LockCountIsNotYetReset()
    {
        var state = new LockoutState(4, T0.AddHours(24).AddMinutes(-1), null, 3, T0);

        var d = Fail(state, T0.AddHours(24));
        Assert.Equal(4, d.State.LockCount);
        Assert.Equal(TimeSpan.FromMinutes(30), d.LockDuration);
    }

    // ---- no extension while locked ----------------------------------------------------------

    [Fact]
    public void RegisterFailure_WhileLocked_ChangesNothingAndNeverExtendsTheLock()
    {
        var state = FailTimes(null, T0, 5).State;
        var until = state.LockedUntilUtc!.Value;

        for (var i = 1; i <= 50; i++)
        {
            var d = Fail(state, T0.AddSeconds(5 + i));
            Assert.False(d.LockStarted);
            Assert.Equal(state, d.State);
            Assert.Equal(until, d.State.LockedUntilUtc);
            state = d.State;
        }
    }

    // ---- retryAfterSeconds and the expiry boundary ------------------------------------------

    [Fact]
    public void RetryAfterSeconds_LockActive_IsTheRemainingTimeRoundedUpAndNeverZero()
    {
        // remaining seconds -> expected: 299.2 shows 300 (never 299 while 299.2 s are left); 0.2 shows 1 (never 0 while locked).
        foreach (var (remaining, expected) in new[] { (300.0, 300), (299.2, 300), (0.2, 1) })
        {
            var state = new LockoutState(0, T0, T0.AddSeconds(remaining), 1, T0);
            Assert.Equal(expected, LoginLockoutPolicy.RetryAfterSeconds(state, T0));
        }
    }

    [Fact]
    public void RetryAfterSeconds_NoStateOrNoLock_IsNull()
    {
        Assert.Null(LoginLockoutPolicy.RetryAfterSeconds(null, T0));
        Assert.Null(LoginLockoutPolicy.RetryAfterSeconds(new LockoutState(3, T0, null, 0, null), T0));
    }

    [Fact]
    public void RetryAfterSeconds_AtTheExactExpiryInstant_LockIsOver()
    {
        var until = T0.AddMinutes(5);
        var state = new LockoutState(0, T0, until, 1, T0);

        Assert.Equal(1, LoginLockoutPolicy.RetryAfterSeconds(state, until.AddTicks(-1)));
        Assert.Null(LoginLockoutPolicy.RetryAfterSeconds(state, until));
    }

    // ---- key normalisation (LoginLockoutService.Key) ----------------------------------------

    [Fact]
    public void Key_AnyCaseOrWhitespace_IsTrimmedAndLowerCased()
    {
        Assert.Equal("admin", LoginLockoutService.Key("Admin"));
        Assert.Equal("admin", LoginLockoutService.Key("  admin  "));
        Assert.Equal("admin", LoginLockoutService.Key("\tAdmin\r\n"));
        Assert.Equal("", LoginLockoutService.Key(null));
        Assert.Equal("", LoginLockoutService.Key("   "));
    }

    [Fact]
    public void Key_LongUsername_IsCutTo50CharactersAfterTrimming()
    {
        Assert.Equal(new string('a', 50), LoginLockoutService.Key("   " + new string('A', 60) + "   "));
        Assert.Equal(49, LoginLockoutService.Key(new string('x', 49)).Length);
        Assert.Equal(LoginLockoutService.Key(new string('a', 50) + "1"), LoginLockoutService.Key(new string('a', 50) + "2"));
    }

    // ---- the disabled setting ---------------------------------------------------------------

    [Fact]
    public async Task LoginLockoutService_Disabled_NeverLocksOrCountsAndNeverTouchesTheDatabase()
    {
        var service = new LoginLockoutService(db: null!, new LoginLockoutOptions { Enabled = false },
            TimeProvider.System, NullLogger<LoginLockoutService>.Instance);
        Assert.False(service.Enabled);

        var check = await service.CheckAsync("admin");
        Assert.Null(check.RetryAfterSeconds);
        for (var i = 0; i < 20; i++)
        {
            var outcome = await service.RegisterFailureAsync("admin");
            Assert.False(outcome.Locked);
            Assert.Equal(0, outcome.FailedCount);
        }
    }
}
