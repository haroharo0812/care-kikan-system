using System.Security.Cryptography;

namespace CareErp.Core.Services;

/// <summary>PBKDF2(SHA-256) でパスワードを保存する。形式: 反復回数.salt.hash(Base64)</summary>
public static class PasswordHasher
{
    private const int Iterations = 210_000;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iter)) return false;
        var salt = Convert.FromBase64String(parts[1]);
        var expected = Convert.FromBase64String(parts[2]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iter, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>8文字以上・英字と数字を含む。</summary>
    public static string? CheckPolicy(string password)
    {
        if (password.Length < 8) return "パスワードは8文字以上にしてください。";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) return "パスワードは英字と数字を両方含めてください。";
        return null;
    }
}
