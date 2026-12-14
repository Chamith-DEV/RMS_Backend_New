namespace RMS.API;

// Keys used to pass auth results between JwtBearer events and later middleware.
public static class AuthItems
{
    public const string FailureCode = "Auth.FailureCode";
    public const string AccessInfo = "Auth.StaffAccessInfo";
}
