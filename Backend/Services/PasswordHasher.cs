using System.Security.Cryptography;
using System.Text;

namespace Vehicle_Booking.Services;

/// <summary>
/// PBKDF2-HMAC-SHA256 password hashing with a versioned, self-describing stored format:
/// $pbkdf2-sha256$&lt;iterations&gt;$&lt;base64 salt&gt;$&lt;base64 derived key&gt;
/// Legacy unsalted SHA-256/Base64 hashes are still verifiable and can be upgraded on successful login.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string stored);
    bool NeedsUpgrade(string stored);
    bool IsLegacyFormat(string stored);
    int? GetIterations(string stored);
}

public sealed class PasswordHasher : IPasswordHasher
{
    /// <summary>Current OWASP-aligned work factor for newly generated hashes.</summary>
    public const int TargetIterations = 600_000;

    /// <summary>Previously used work factor; hashes with this count remain valid and are upgraded on login.</summary>
    public const int LegacyIterations = 100_000;

    private const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private const string Prefix = "$pbkdf2-sha256$";

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, TargetIterations, HashAlgorithmName.SHA256, KeyBytes);
        return string.Concat(Prefix, TargetIterations.ToString(), "$",
            Convert.ToBase64String(salt), "$", Convert.ToBase64String(key));
    }

    /// <summary>Returns the stored iteration count for PBKDF2 hashes, or null for legacy/malformed values.</summary>
    public int? GetIterations(string stored)
    {
        if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var parts = stored.Split('$');
        if (parts.Length != 5 || !string.Equals(parts[1], "pbkdf2-sha256", StringComparison.Ordinal)) return null;
        return int.TryParse(parts[2], out var iterations) && iterations is > 0 and <= 5_000_000 ? iterations : null;
    }

    public bool Verify(string password, string stored)
    {
        if (password is null || string.IsNullOrEmpty(stored)) return false;
        return stored.StartsWith(Prefix, StringComparison.Ordinal)
            ? VerifyPbkdf2(password, stored)
            : VerifyLegacy(password, stored);
    }

    public bool NeedsUpgrade(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return true; // legacy SHA-256
        var iterations = GetIterations(stored);
        return iterations is null || iterations.Value < TargetIterations;
    }

    public bool IsLegacyFormat(string stored) =>
        !string.IsNullOrEmpty(stored) && !stored.StartsWith(Prefix, StringComparison.Ordinal);

    public bool VerifyLegacy(string password, string stored)
    {
        if (password is null || string.IsNullOrEmpty(stored)) return false;
        try
        {
            var candidate = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(stored));
        }
        catch (FormatException) { return false; }
    }

    private static bool VerifyPbkdf2(string password, string stored)
    {
        var parts = stored.Split('$');
        // "$pbkdf2-sha256$<iterations>$<salt>$<key>" splits into 5 pieces (leading empty string).
        if (parts.Length != 5 || !string.Equals(parts[1], "pbkdf2-sha256", StringComparison.Ordinal)) return false;
        if (!int.TryParse(parts[2], out var iterations) || iterations is < 1 or > 5_000_000) return false;

        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(parts[3]);
            expected = Convert.FromBase64String(parts[4]);
        }
        catch (FormatException) { return false; }

        if (salt.Length == 0 || expected.Length == 0) return false;

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
