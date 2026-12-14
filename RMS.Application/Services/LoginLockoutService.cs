using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class LoginLockoutService : ILoginLockoutService
{
    private const int MaxAttempts = 3;

    private readonly RMSDbContext _db;
    private readonly LoginLockoutOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<LoginLockoutService> _logger;

    public LoginLockoutService(RMSDbContext db, LoginLockoutOptions options, TimeProvider time,
        ILogger<LoginLockoutService> logger)
    {
        _db = db;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public bool Enabled => _options.Enabled;

    public static string Key(string? username)
    {
        var key = (username ?? string.Empty).Trim().ToLowerInvariant();
        return key.Length > LoginLockout.MaxKeyLength ? key[..LoginLockout.MaxKeyLength] : key;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private static LockoutState ToState(LoginLockout r) =>
        new(r.FailedCount, r.WindowStartUtc, r.LockedUntilUtc, r.LockCount, r.LastLockUtc);

    public async Task<LockoutCheck> CheckAsync(string? username)
    {
        if (!_options.Enabled) return new LockoutCheck(null, false);
        try
        {
            var key = Key(username);
            var row = await _db.LoginLockouts.AsNoTracking().FirstOrDefaultAsync(l => l.UsernameKey == key);
            return row == null
                ? new LockoutCheck(null, false)
                : new LockoutCheck(LoginLockoutPolicy.RetryAfterSeconds(ToState(row), Now), true);
        }
        catch (Exception ex)
        {
            // Fail open (see the interface comment). The password check still runs.
            _logger.LogError("Login lockout check failed ({ErrorType}); sign-in continues without it.",
                ex.GetType().Name);
            return new LockoutCheck(null, false);
        }
    }

    public async Task<LockoutOutcome> RegisterFailureAsync(string? username)
    {
        var none = new LockoutOutcome(false, 0, 0, TimeSpan.Zero, null);
        if (!_options.Enabled) return none;

        var key = Key(username);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            LoginLockout? row = null;
            try
            {
                var now = Now;
                row = await _db.LoginLockouts.FirstOrDefaultAsync(l => l.UsernameKey == key);
                var decision = LoginLockoutPolicy.RegisterFailure(row == null ? null : ToState(row), now, _options);

                if (row == null)
                {
                    // Keep the table small: unknown usernames also get rows, so idle ones are removed here.
                    var cutoff = now - TimeSpan.FromHours(_options.CleanupAfterHours);
                    await _db.LoginLockouts
                        .Where(l => l.LastFailureUtc < cutoff && (l.LockedUntilUtc == null || l.LockedUntilUtc < now))
                        .ExecuteDeleteAsync();

                    row = new LoginLockout { UsernameKey = key };
                    _db.LoginLockouts.Add(row);
                }

                var s = decision.State;
                row.FailedCount = s.FailedCount;
                row.WindowStartUtc = s.WindowStartUtc;
                row.LockedUntilUtc = s.LockedUntilUtc;
                row.LockCount = s.LockCount;
                row.LastLockUtc = s.LastLockUtc;
                row.LastFailureUtc = now;

                await _db.SaveChangesAsync();

                return new LockoutOutcome(decision.LockStarted, s.FailedCount, s.LockCount,
                    decision.LockDuration, s.LockedUntilUtc);
            }
            catch (Exception ex) when (ex is DbUpdateException or DbUpdateConcurrencyException)
            {
                // Two failures for the same username at the same moment (or the same new key inserted twice):
                // forget only this row and read it again.
                if (row != null) _db.Entry(row).State = EntityState.Detached;
                if (attempt == MaxAttempts)
                {
                    _logger.LogError("Login lockout counter could not be updated after {Attempts} tries.", MaxAttempts);
                    return none;
                }
            }
            catch (Exception ex)
            {
                if (row != null) _db.Entry(row).State = EntityState.Detached;
                _logger.LogError("Login lockout counter update failed ({ErrorType}).", ex.GetType().Name);
                return none;
            }
        }
        return none;
    }

    public async Task<bool> ClearAsync(string? username)
    {
        var key = Key(username);
        var now = Now;
        var row = await _db.LoginLockouts.AsNoTracking().FirstOrDefaultAsync(l => l.UsernameKey == key);
        if (row == null) return false;

        var wasLocked = LoginLockoutPolicy.RetryAfterSeconds(ToState(row), now) != null;
        await _db.LoginLockouts.Where(l => l.UsernameKey == key).ExecuteDeleteAsync();
        return wasLocked;
    }
}
