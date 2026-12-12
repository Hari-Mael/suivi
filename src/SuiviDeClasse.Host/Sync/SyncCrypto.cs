using System;
using System.Security.Cryptography;
using System.Text;

namespace SuiviDeClasse.Host.Sync
{
    internal static class SyncCrypto
    {
        public static string Seal(string token, string plaintext)
        {
            byte[] encKey;
            byte[] macKey;
            DeriveKeys(token, out encKey, out macKey);

            byte[] iv = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(iv);
            }

            byte[] cipher;
            using (Aes aes = Aes.Create())
            {
                aes.Key = encKey;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                {
                    byte[] data = Encoding.UTF8.GetBytes(plaintext);
                    cipher = encryptor.TransformFinalBlock(data, 0, data.Length);
                }
            }

            byte[] body = Concat(iv, cipher);
            byte[] mac;
            using (var hmac = new HMACSHA256(macKey))
            {
                mac = hmac.ComputeHash(body);
            }
            return Convert.ToBase64String(Concat(body, mac));
        }

        public static string Open(string token, string envelope)
        {
            byte[] all;
            try
            {
                all = Convert.FromBase64String(envelope);
            }
            catch (FormatException)
            {
                return null;
            }
            if (all.Length < 64)
            {
                return null;
            }

            byte[] encKey;
            byte[] macKey;
            DeriveKeys(token, out encKey, out macKey);

            int bodyLength = all.Length - 32;
            byte[] body = new byte[bodyLength];
            Buffer.BlockCopy(all, 0, body, 0, bodyLength);
            byte[] mac = new byte[32];
            Buffer.BlockCopy(all, bodyLength, mac, 0, 32);

            byte[] expected;
            using (var hmac = new HMACSHA256(macKey))
            {
                expected = hmac.ComputeHash(body);
            }
            if (!ConstantEquals(mac, expected))
            {
                return null;
            }

            byte[] iv = new byte[16];
            Buffer.BlockCopy(body, 0, iv, 0, 16);
            int cipherLength = bodyLength - 16;
            byte[] cipher = new byte[cipherLength];
            Buffer.BlockCopy(body, 16, cipher, 0, cipherLength);

            try
            {
                using (Aes aes = Aes.Create())
                {
                    aes.Key = encKey;
                    aes.IV = iv;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    using (ICryptoTransform decryptor = aes.CreateDecryptor())
                    {
                        byte[] plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                        return Encoding.UTF8.GetString(plain);
                    }
                }
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        private static void DeriveKeys(string token, out byte[] encKey, out byte[] macKey)
        {
            byte[] tokenBytes = Encoding.UTF8.GetBytes(token);
            using (var hmac = new HMACSHA256(tokenBytes))
            {
                encKey = hmac.ComputeHash(Encoding.UTF8.GetBytes("suivi-enc-v1"));
            }
            using (var hmac = new HMACSHA256(tokenBytes))
            {
                macKey = hmac.ComputeHash(Encoding.UTF8.GetBytes("suivi-mac-v1"));
            }
        }

        private static bool ConstantEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        private static byte[] Concat(byte[] a, byte[] b)
        {
            byte[] result = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, result, 0, a.Length);
            Buffer.BlockCopy(b, 0, result, a.Length, b.Length);
            return result;
        }
    }
}
