namespace RMS.Application.Services;

public static class TokenFreshness
{
    // A token is stale when it has no iat, or when it was issued before the staff
    // member's last password change. Compared at whole-second precision: the token
    // issued by change-password in the same second as PasswordChangedAt stays valid.
    public static bool IsStale(long? issuedAtUnixSeconds, DateTime? passwordChangedAtUtc)
    {
        if (issuedAtUnixSeconds == null) return true;
        if (passwordChangedAtUtc == null) return false;

        var changed = DateTime.SpecifyKind(passwordChangedAtUtc.Value, DateTimeKind.Utc);
        var changedSeconds = new DateTimeOffset(changed).ToUnixTimeSeconds(); // truncates to seconds
        return issuedAtUnixSeconds.Value < changedSeconds;
    }
}
