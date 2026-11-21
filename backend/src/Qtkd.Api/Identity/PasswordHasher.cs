using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Qtkd.Api.Identity;

/// <summary>
/// Cơ chế băm và kiểm tra mật khẩu sử dụng PBKDF2-HMAC-SHA256 chuẩn (UC-07.2, UC-08, UC-23, UC-24).
/// </summary>
public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyHashedPassword(string hashedPassword, string providedPassword);
}

public class PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;
    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

    public string HashPassword(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var subkey = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, Algorithm, KeySize);

        var output = new byte[1 + 4 + 4 + SaltSize + KeySize];
        output[0] = 0x01; // version marker
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(1, 4), Iterations);
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(5, 4), SaltSize);
        Buffer.BlockCopy(salt, 0, output, 9, SaltSize);
        Buffer.BlockCopy(subkey, 0, output, 9 + SaltSize, KeySize);

        return Convert.ToBase64String(output);
    }

    public bool VerifyHashedPassword(string hashedPassword, string providedPassword)
    {
        if (string.IsNullOrWhiteSpace(hashedPassword) || string.IsNullOrWhiteSpace(providedPassword))
            return false;

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(hashedPassword);
        }
        catch
        {
            return false;
        }

        if (decoded.Length < 1 + 4 + 4 + SaltSize + KeySize || decoded[0] != 0x01)
            return false;

        var iterations = BinaryPrimitives.ReadInt32BigEndian(decoded.AsSpan(1, 4));
        var saltLength = BinaryPrimitives.ReadInt32BigEndian(decoded.AsSpan(5, 4));
        if (saltLength != SaltSize || decoded.Length != 1 + 4 + 4 + saltLength + KeySize)
            return false;

        var salt = new byte[saltLength];
        Buffer.BlockCopy(decoded, 9, salt, 0, saltLength);

        var expectedSubkey = new byte[KeySize];
        Buffer.BlockCopy(decoded, 9 + saltLength, expectedSubkey, 0, KeySize);

        var actualSubkey = Rfc2898DeriveBytes.Pbkdf2(providedPassword, salt, iterations, Algorithm, KeySize);
        return CryptographicOperations.FixedTimeEquals(actualSubkey, expectedSubkey);
    }
}
