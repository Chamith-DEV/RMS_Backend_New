using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using RMS.Tests.Support;

namespace RMS.Tests.Security;

// The service on a real (SQLite) LoginLockouts table. Seeded staff: "admin", "cashier", "waiter", "kitchen".
public class LoginLockoutServiceTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);
    private readonly SqliteTestDb _sqlite = new();
    private readonly FakeTime _time = new(Start);

    public void Dispose() => _sqlite.Dispose();

    // A new service (and context) per call, as in separate requests; time is shared.
    private LoginLockoutService NewService() =>
        new(_sqlite.Create(), new LoginLockoutOptions(), _time, NullLogger<LoginLockoutService>.Instance);

    private async Task FailAsync(string username, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await NewService().RegisterFailureAsync(username);
            _time.Advance(TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public async Task RegisterFailureAsync_FourFailures_DoNotLockButTheFifthLocksForFiveMinutes()
    {
        await FailAsync("waiter", 4);
        Assert.Null((await NewService().CheckAsync("waiter")).RetryAfterSeconds);

        var fifth = await NewService().RegisterFailureAsync("waiter");

        Assert.True(fifth.Locked);
        Assert.Equal(TimeSpan.FromMinutes(5), fifth.LockDuration);
        var check = await NewService().CheckAsync("waiter");
        Assert.Equal(300, check.RetryAfterSeconds);
    }

    [Fact]
    public async Task ClearAsync_AfterThreeFailures_ResetsTheCounterSoFourMoreDoNotLock()
    {
        await FailAsync("cashier", 3);                       // a correct password now clears the row
        await NewService().ClearAsync("cashier");
        Assert.False((await NewService().CheckAsync("cashier")).RowExists);

        await FailAsync("cashier", 4);
        Assert.Null((await NewService().CheckAsync("cashier")).RetryAfterSeconds);
    }

    [Fact]
    public async Task CheckAsync_AfterTheLockTimeHasPassed_AllowsSignInAgain()
    {
        await FailAsync("waiter", 5);
        Assert.NotNull((await NewService().CheckAsync("waiter")).RetryAfterSeconds);

        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Null((await NewService().CheckAsync("waiter")).RetryAfterSeconds);
    }

    [Fact]
    public async Task RegisterFailureAsync_UnknownUsername_IsTreatedExactlyLikeAKnownOne()
    {
        // "admin" exists in the seed data, "nobody-here" does not.
        LockoutOutcome? known = null, unknown = null;
        for (var i = 0; i < 5; i++)
        {
            known = await NewService().RegisterFailureAsync("admin");
            unknown = await NewService().RegisterFailureAsync("nobody-here");
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.True(known!.Locked);
        Assert.True(unknown!.Locked);
        Assert.Equal(known.LockDuration, unknown.LockDuration);
        Assert.Equal(known.LockCount, unknown.LockCount);
        var a = await NewService().CheckAsync("admin");
        var b = await NewService().CheckAsync("nobody-here");
        Assert.Equal(a.RetryAfterSeconds, b.RetryAfterSeconds);
    }

    [Fact]
    public async Task ClearAsync_ActiveLock_RemovesItAndReportsThatItWasLocked()
    {
        await FailAsync("kitchen", 5);
        Assert.NotNull((await NewService().CheckAsync("kitchen")).RetryAfterSeconds);

        var wasLocked = await NewService().ClearAsync("kitchen");

        Assert.True(wasLocked);
        var after = await NewService().CheckAsync("kitchen");
        Assert.Null(after.RetryAfterSeconds);
        Assert.False(after.RowExists);
        Assert.False(await NewService().ClearAsync("kitchen"));   // nothing left to clear
    }

    [Fact]
    public async Task RegisterFailureAsync_DifferentCaseAndSpaces_ShareOneCounter()
    {
        foreach (var variant in new[] { "Waiter", " waiter ", "WAITER", "waiter", "wAiTeR" })
            await NewService().RegisterFailureAsync(variant);

        Assert.NotNull((await NewService().CheckAsync("waiter")).RetryAfterSeconds);
        using var db = _sqlite.Create();
        Assert.Equal(1, await db.LoginLockouts.CountAsync());
    }
}
