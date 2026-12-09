using System.Security.Cryptography;

namespace IlawAtbp.Api;

/// <summary>
/// PBKDF2-SHA256 hashing for 4-digit associate PINs. A bare 4-digit PIN has only
/// 10,000 possibilities, so the per-verification cost and the login rate limiter are
/// what make it defensible; neither is optional.
/// </summary>
public static class PinHasher
{
    const int Iterations = 100_000;
    const int SaltBytes = 16;
    const int HashBytes = 32;

    public static (string Hash, string Salt) Create(string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pin);

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    /// <summary>Constant-time comparison so a wrong PIN cannot be narrowed by timing.</summary>
    public static bool Verify(string pin, string hash, string salt)
    {
        if (string.IsNullOrEmpty(pin) || string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(salt))
            return false;

        try
        {
            var saltBytes = Convert.FromBase64String(salt);
            var expected = Convert.FromBase64String(hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(pin, saltBytes, Iterations, HashAlgorithmName.SHA256, expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
