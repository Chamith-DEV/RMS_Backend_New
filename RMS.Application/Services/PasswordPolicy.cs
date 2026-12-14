namespace RMS.Application.Services;

// The single place that decides what an acceptable password is.
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 72; // BCrypt ignores everything past 72 bytes

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "passw0rd", "p@ssw0rd",
        "12345678", "123456789", "1234567890", "11111111", "00000000", "87654321",
        "qwerty123", "qwertyui", "qwertyuiop", "1q2w3e4r", "abc12345", "abcd1234",
        "iloveyou", "letmein1", "welcome1", "welcome123", "admin123", "administrator",
        "changeme", "changeme1", "restaurant", "restaurant1", "monkey123", "football1"
    };

    // Returns a plain-language reason, or null when the password is acceptable.
    // The message never contains the password itself.
    public static string? Validate(string? password, string? username)
    {
        if (string.IsNullOrEmpty(password))
            return "Password is required.";
        if (password.Length < MinLength)
            return $"Password must be at least {MinLength} characters.";
        if (password.Length > MaxLength)
            return $"Password must be at most {MaxLength} characters.";
        if (!string.IsNullOrEmpty(username) &&
            string.Equals(password, username, StringComparison.OrdinalIgnoreCase))
            return "Password must be different from the username.";
        if (Common.Contains(password))
            return "That password is too common. Choose a less guessable one.";
        return null;
    }
}
