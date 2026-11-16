namespace GaleriaApi.Application.Interfaces.Security;

public interface IPasswordHasher
{
    (byte[] hash, byte[] salt, string algorithm, int iterations) HashPassword(string password);
    bool VerifyPassword(string password, byte[] hash, byte[] salt, int iterations);
}
