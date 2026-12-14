namespace RMS.Domain.DEntities
{
    public enum LoginStatus
    {
        Success,
        Failed
    }

    public class LoginLog
    {
        public int LoginLogID { get; set; }

        public int? StaffID { get; set; }
        public Staff? Staff { get; set; }

        public string UsernameAttempted { get; set; } = string.Empty;
        public DateTime LoginTime { get; set; } = DateTime.UtcNow;
        public DateTime? LogoutTime { get; set; }
        public LoginStatus Status { get; set; }
        public string? DeviceInfo { get; set; }
    }
}
