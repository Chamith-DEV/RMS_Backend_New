using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RMS.Application.Interfaces;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class StaffAccessCache : IStaffAccessCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(20);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<int, (StaffAccessInfo Info, DateTime ExpiresUtc)> _entries = new();

    public StaffAccessCache(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<StaffAccessInfo?> GetAsync(int staffId)
    {
        if (_entries.TryGetValue(staffId, out var hit) && hit.ExpiresUtc > DateTime.UtcNow)
            return hit.Info;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RMSDbContext>();

        var info = await db.Staff
            .AsNoTracking()
            .Where(s => s.StaffID == staffId)
            .Select(s => new StaffAccessInfo(
                s.IsActive, s.Role.RoleName, s.MustChangePassword, s.PasswordChangedAt))
            .FirstOrDefaultAsync();

        if (info == null)
        {
            _entries.TryRemove(staffId, out _);
            return null;
        }

        _entries[staffId] = (info, DateTime.UtcNow + Ttl);
        return info;
    }

    public void Evict(int staffId) => _entries.TryRemove(staffId, out _);
}
