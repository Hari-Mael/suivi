using System;
using System.Security.Cryptography;

namespace SuiviDeClasse.Host.Sync
{
    public sealed class PairingCode
    {
        private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
        private const int MaxAttempts = 5;

        private readonly object gate = new object();
        private string code;
        private DateTime expiresAt;
        private int failedAttempts;

        public PairingCode()
        {
            Renew();
        }

        public string Current
        {
            get { lock (gate) { return code; } }
        }

        public DateTime ExpiresAt
        {
            get { lock (gate) { return expiresAt; } }
        }

        public void Renew()
        {
            lock (gate)
            {
                code = NewSixDigitCode();
                expiresAt = DateTime.UtcNow.Add(Lifetime);
                failedAttempts = 0;
            }
        }

        public bool TryConsume(string candidate)
        {
            lock (gate)
            {
                if (DateTime.UtcNow > expiresAt)
                {
                    return false;
                }

                if (string.Equals(candidate, code, StringComparison.Ordinal))
                {
                    Renew();
                    return true;
                }

                failedAttempts++;
                if (failedAttempts >= MaxAttempts)
                {
                    Renew();
                }
                return false;
            }
        }

        private static string NewSixDigitCode()
        {
            using (var rng = new RNGCryptoServiceProvider())
            {
                byte[] bytes = new byte[4];
                rng.GetBytes(bytes);
                uint value = BitConverter.ToUInt32(bytes, 0) % 1000000;
                return value.ToString("D6");
            }
        }
    }
}
