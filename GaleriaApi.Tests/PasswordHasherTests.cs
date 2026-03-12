using GaleriaApi.Infrastructure.Security;
using Xunit;

namespace GaleriaApi.Tests;

public sealed class PasswordHasherTests
{
    [Fact]
    public void HashAndVerify_WithCorrectPassword_ReturnsTrue()
    {
        var hasher = new PasswordHasher();
        const string password = "MyStrongPassword!123";

        var (hash, salt, _, iterations) = hasher.HashPassword(password);

        var isValid = hasher.VerifyPassword(password, hash, salt, iterations);

        Assert.True(isValid);
    }

    [Fact]
    public void Verify_WithWrongPassword_ReturnsFalse()
    {
        var hasher = new PasswordHasher();
        const string password = "MyStrongPassword!123";

        var (hash, salt, _, iterations) = hasher.HashPassword(password);

        var isValid = hasher.VerifyPassword("WrongPassword!999", hash, salt, iterations);

        Assert.False(isValid);
    }
}
