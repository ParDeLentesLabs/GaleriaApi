using System.Security.Cryptography;
using GaleriaApi.Application.Interfaces.Security;

namespace GaleriaApi.Infrastructure.Security;

public sealed class PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 32;
    private const int HashSize = 64;
    private const int DefaultIterations = 100000;

    public (byte[] hash, byte[] salt, string algorithm, int iterations) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, DefaultIterations, HashAlgorithmName.SHA512, HashSize);
        return (hash, salt, "PBKDF2-SHA512", DefaultIterations);
    }

    public bool VerifyPassword(string password, byte[] hash, byte[] salt, int iterations)
    {
        var computed = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, hash.Length);
        return CryptographicOperations.FixedTimeEquals(computed, hash);
    }
}
