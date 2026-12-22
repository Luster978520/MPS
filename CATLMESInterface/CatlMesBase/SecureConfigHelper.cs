using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CatlMesBase
{
    /// <summary>
    /// 配置敏感字段（PassWord）AES 加解密工具类。
    /// 使用固定密钥（Rfc2898DeriveBytes 派生），加密结果以 "enc:" 前缀标记，以便与旧明文兼容。
    /// </summary>
    public static class SecureConfigHelper
    {
        /// <summary>加密密文的前缀标记，用于识别与向后兼容。</summary>
        public const string EncPrefix = "enc:";

        private const string Passphrase = "CATL_MPS_SECURE_CONFIG_2024";
        private static readonly byte[] Salt = new byte[]
        {
            0x4D, 0x50, 0x53, 0x2D, 0x53, 0x41, 0x4C, 0x54,
            0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77
        };
        private const int KeySize = 32;
        private const int IvSize = 16;
        private const int Iterations = 10000;

        /// <summary>是否已加密（带 enc: 前缀）。</summary>
        public static bool IsEncrypted(string value)
        {
            return !string.IsNullOrEmpty(value) && value.StartsWith(EncPrefix, StringComparison.Ordinal);
        }

        /// <summary>使用固定密钥 AES 加密，返回带 enc: 前缀的 Base64 密文。</summary>
        public static string Encrypt(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext))
            {
                return plaintext;
            }
            if (IsEncrypted(plaintext))
            {
                return plaintext;
            }

            using (var deriveBytes = new Rfc2898DeriveBytes(Passphrase, Salt, Iterations))
            {
                byte[] key = deriveBytes.GetBytes(KeySize);
                byte[] iv = deriveBytes.GetBytes(IvSize);

                using (var aes = Aes.Create())
                {
                    aes.Key = key;
                    aes.IV = iv;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;

                    using (var encryptor = aes.CreateEncryptor())
                    using (var ms = new MemoryStream())
                    {
                        using (var cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
                        using (var writer = new StreamWriter(cs, Encoding.UTF8))
                        {
                            writer.Write(plaintext);
                        }
                        return EncPrefix + Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
        }

        /// <summary>解密带 enc: 前缀的密文，返回明文；非加密值原样返回。</summary>
        public static string Decrypt(string ciphertext)
        {
            if (string.IsNullOrEmpty(ciphertext))
            {
                return ciphertext;
            }
            if (!IsEncrypted(ciphertext))
            {
                return ciphertext;
            }

            byte[] buffer;
            try
            {
                buffer = Convert.FromBase64String(ciphertext.Substring(EncPrefix.Length));
            }
            catch (FormatException)
            {
                throw new CryptographicException("密文格式不正确，无法解密。");
            }

            using (var deriveBytes = new Rfc2898DeriveBytes(Passphrase, Salt, Iterations))
            {
                byte[] key = deriveBytes.GetBytes(KeySize);
                byte[] iv = deriveBytes.GetBytes(IvSize);

                using (var aes = Aes.Create())
                {
                    aes.Key = key;
                    aes.IV = iv;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;

                    using (var decryptor = aes.CreateDecryptor())
                    using (var ms = new MemoryStream(buffer))
                    using (var cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read))
                    using (var reader = new StreamReader(cs, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
            }
        }
    }
}