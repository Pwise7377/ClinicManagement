using System.Security.Cryptography;
using System.Text;

namespace ClinicManagement.App.Services.Authentication;

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string AlgorithmPrefix = "PBKDF2-SHA256";
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int DefaultIterations = 100_000;
    private const int MinIterations = 10_000;
    private const int MaxIterations = 2_000_000;

    public string Hash(ReadOnlySpan<char> password)
    {
        if (password.IsEmpty)
        {
            throw new ArgumentException("Mật khẩu không được để trống.", nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var passwordBytes = GetUtf8Bytes(password);
        byte[]? derivedKey = null;

        try
        {
            derivedKey = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                salt,
                DefaultIterations,
                HashAlgorithmName.SHA256,
                KeySize);

            return $"{AlgorithmPrefix}${DefaultIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(derivedKey)}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (derivedKey is not null)
            {
                CryptographicOperations.ZeroMemory(derivedKey);
            }
        }
    }

    public bool Verify(ReadOnlySpan<char> password, string storedHash)
    {
        if (password.IsEmpty || string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], AlgorithmPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(parts[1], out var iterations) || iterations < MinIterations || iterations > MaxIterations)
        {
            return false;
        }

        byte[] salt;
        byte[] expectedKey;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expectedKey = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length < SaltSize || expectedKey.Length == 0)
        {
            return false;
        }

        var passwordBytes = GetUtf8Bytes(password);
        byte[]? computedKey = null;

        try
        {
            computedKey = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedKey.Length);

            return CryptographicOperations.FixedTimeEquals(computedKey, expectedKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (computedKey is not null)
            {
                CryptographicOperations.ZeroMemory(computedKey);
            }
        }
    }

    private static byte[] GetUtf8Bytes(ReadOnlySpan<char> chars)
    {
        var byteCount = Encoding.UTF8.GetByteCount(chars);
        var bytes = new byte[byteCount];
        Encoding.UTF8.GetBytes(chars, bytes);
        return bytes;
    }
}
