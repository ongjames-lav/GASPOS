using System.Text.RegularExpressions;

namespace IlawAtbp.Api;

/// <summary>
/// Sign-in passwords and usernames. Passwords are hashed like PINs (PBKDF2, salted). An account made before
/// passwords existed has none yet: until it sets one, its 4-digit PIN is accepted as its password.
/// </summary>
public static partial class Passwords
{
    public const int MinLength = 4; // as short as a PIN, by request; the lockouts are what guard it
    public const int MaxLength = 100;

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{2,31}$")]
    private static partial Regex UsernameShape();

    /// <summary>How a username is stored and compared: trimmed, lower case.</summary>
    public static string NormaliseUsername(string? username) => username?.Trim().ToLowerInvariant() ?? "";

    public static string? UsernameProblem(string? username) =>
        UsernameShape().IsMatch(NormaliseUsername(username))
            ? null
            : "A username is 3-32 letters, digits, dots, dashes or underscores, with no spaces.";

    public static string? PasswordProblem(string? password) =>
        password is { Length: >= MinLength and <= MaxLength } ? null : $"A password is {MinLength}-{MaxLength} characters.";

    public static bool NeedsPassword(Associate associate) => associate.PasswordHash == "";

    /// <summary>Checks a typed password against the account's password, or against its PIN while it has none.</summary>
    public static bool Verify(Associate associate, string password) =>
        NeedsPassword(associate)
            ? PinHasher.Verify(password, associate.PinHash, associate.PinSalt)
            : PinHasher.Verify(password, associate.PasswordHash, associate.PasswordSalt);

    public static void Set(Associate associate, string password)
    {
        (associate.PasswordHash, associate.PasswordSalt) = PinHasher.Create(password);
    }

    static readonly (string Hash, string Salt) Decoy = PinHasher.Create(Guid.NewGuid().ToString("N"));

    /// <summary>
    /// The same work as a real check, for a username that does not exist: otherwise the time a refusal takes
    /// tells a stranger which usernames are real.
    /// </summary>
    public static void SpendTheSameTime(string password) => PinHasher.Verify(password, Decoy.Hash, Decoy.Salt);
}
