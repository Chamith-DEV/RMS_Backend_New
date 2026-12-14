namespace RMS.Application.Interfaces;

public record StaffAccessInfo(
    bool IsActive, string RoleName, bool MustChangePassword, DateTime? PasswordChangedAt);

// Short-lived cache of the per-user facts checked on every authenticated request.
public interface IStaffAccessCache
{
    // Null when the staff member no longer exists.
    Task<StaffAccessInfo?> GetAsync(int staffId);

    // Must be called after every change to a staff member.
    void Evict(int staffId);
}

// Implemented by the API layer (SignalR lives there): drops a user's open hub connections.
public interface IStaffSessionRevoker
{
    void RevokeConnections(int staffId);
}
