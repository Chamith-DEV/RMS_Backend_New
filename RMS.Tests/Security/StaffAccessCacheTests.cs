using Microsoft.Extensions.DependencyInjection;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using RMS.Infrastructure.Data;
using RMS.Tests.Support;

namespace RMS.Tests.Security;

// The 20-second cache of per-user facts checked on every request. Seeded: staff 3 is an active Waiter.
// Not covered here: the 20 s expiry itself (the cache reads DateTime.UtcNow directly, so it would need a real wait).
public class StaffAccessCacheTests : IDisposable
{
    private const int WaiterId = 3;
    private readonly SqliteTestDb _sqlite = new();
    private readonly ServiceProvider _services;
    private readonly StaffAccessCache _cache;

    public StaffAccessCacheTests()
    {
        _services = new ServiceCollection()
            .AddScoped<RMSDbContext>(_ => _sqlite.Create())
            .BuildServiceProvider();
        _cache = new StaffAccessCache(_services.GetRequiredService<IServiceScopeFactory>());
    }

    public void Dispose()
    {
        _services.Dispose();
        _sqlite.Dispose();
    }

    private void ChangeStaff(Action<RMS.Domain.DEntities.Staff> change)
    {
        using var db = _sqlite.Create();
        var staff = db.Staff.Single(s => s.StaffID == WaiterId);
        change(staff);
        db.SaveChanges();
    }

    [Fact]
    public async Task GetAsync_SecondCallWithinTheWindow_ReturnsTheCachedValueEvenIfTheDatabaseChanged()
    {
        var first = await _cache.GetAsync(WaiterId);
        Assert.Equal("Waiter", first!.RoleName);

        ChangeStaff(s => s.RoleID = 2);   // becomes Cashier in the database, but nobody called Evict

        var second = await _cache.GetAsync(WaiterId);
        Assert.Same(first, second);
        Assert.Equal("Waiter", second!.RoleName);
    }

    [Fact]
    public async Task Evict_AfterARoleChange_NextCallReadsTheNewRole()
    {
        await _cache.GetAsync(WaiterId);
        ChangeStaff(s => s.RoleID = 2);

        _cache.Evict(WaiterId);

        Assert.Equal("Cashier", (await _cache.GetAsync(WaiterId))!.RoleName);
    }

    [Fact]
    public async Task Evict_AfterDeactivation_NextCallShowsTheAccountAsInactive()
    {
        Assert.True((await _cache.GetAsync(WaiterId))!.IsActive);
        ChangeStaff(s => s.IsActive = false);

        _cache.Evict(WaiterId);

        Assert.False((await _cache.GetAsync(WaiterId))!.IsActive);
    }

    [Fact]
    public async Task Evict_AfterAPasswordChange_NextCallSeesTheNewPasswordChangedAt()
    {
        Assert.Null((await _cache.GetAsync(WaiterId))!.PasswordChangedAt);
        var changedAt = new DateTime(2026, 11, 18, 9, 30, 0, DateTimeKind.Utc);
        ChangeStaff(s => { s.PasswordChangedAt = changedAt; s.MustChangePassword = false; });

        _cache.Evict(WaiterId);

        Assert.Equal(changedAt, (await _cache.GetAsync(WaiterId))!.PasswordChangedAt);
    }

    [Fact]
    public async Task GetAsync_UnknownStaffId_ReturnsNull()
    {
        Assert.Null(await _cache.GetAsync(9999));
    }
}
