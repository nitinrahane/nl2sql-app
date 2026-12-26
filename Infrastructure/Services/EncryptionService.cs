using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Nl2Sql.Core.Interfaces;

namespace Nl2Sql.Infrastructure.Services;

public class EncryptionService : IEncryptionService
{
    private readonly byte[] _key;
    private readonly byte[] _iv;

    public EncryptionService(IConfiguration configuration)
    {
        var keyString = configuration["Encryption:Key"];
        var ivString = configuration["Encryption:IV"];
        var allowDevFallback = string.Equals(
            configuration["ASPNETCORE_ENVIRONMENT"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
            "Development",
            StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(keyString) || string.IsNullOrWhiteSpace(ivString))
        {
            if (!allowDevFallback)
            {
                throw new InvalidOperationException("Encryption:Key and Encryption:IV must be configured.");
            }

            keyString = "EnterpriseGradeKey123456789012345";
            ivString = "EnterpriseIV1234";
        }

        if (keyString.Length < 32 || ivString.Length < 16)
        {
            throw new InvalidOperationException("Encryption:Key must be at least 32 characters and Encryption:IV at least 16.");
        }

        _key = Encoding.UTF8.GetBytes(keyString[..32]);
        _iv = Encoding.UTF8.GetBytes(ivString[..16]);
    }

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return plainText;

        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = _iv;

        var encryptor = aes.CreateEncryptor(aes.Key, aes.IV);

        using var ms = new MemoryStream();
        using (var cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
        {
            using (var sw = new StreamWriter(cs))
            {
                sw.Write(plainText);
            }
        }

        return Convert.ToBase64String(ms.ToArray());
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return cipherText;

        try
        {
            using var aes = Aes.Create();
            aes.Key = _key;
            aes.IV = _iv;

            var decryptor = aes.CreateDecryptor(aes.Key, aes.IV);

            using var ms = new MemoryStream(Convert.FromBase64String(cipherText));
            using var cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read);
            using var sr = new StreamReader(cs);
            
            return sr.ReadToEnd();
        }
        catch
        {
            // If decryption fails, it might be that the text was not encrypted (e.g., legacy data)
            // In a strict enterprise app, you should log this and handle it accordingly.
            return cipherText;
        }
    }
}
