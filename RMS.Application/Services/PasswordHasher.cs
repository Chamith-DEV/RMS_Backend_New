namespace RMS.Application.Services;

// One hasher for login, create, reset and change-password (BCrypt, work factor 12).
public static class PasswordHasher
{
    public const int WorkFactor = 12;

    public static string Hash(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, workFactor: WorkFactor);

    public static bool Verify(string password, string hash) =>
        BCrypt.Net.BCrypt.Verify(password, hash);
}
