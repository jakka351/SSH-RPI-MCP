using System;
using System.Security.Cryptography;
using System.Text;

namespace RpiSshMcp.Core
{
    /// <summary>
    /// A saved Raspberry Pi connection. Secrets are stored DPAPI-encrypted
    /// (CurrentUser scope), so profiles.json never contains plain text passwords.
    /// </summary>
    public class ConnectionProfile
    {
        public string Name = "default";
        public string Host = "raspberrypi.local";
        public int Port = 22;
        public string Username = "pi";

        /// <summary>"password" or "key"</summary>
        public string AuthMethod = "password";

        public string EncryptedPassword;            // DPAPI, base64
        public string PrivateKeyPath;               // OpenSSH / PEM private key file
        public string EncryptedKeyPassphrase;       // DPAPI, base64

        /// <summary>Gate for the MCP "power" tool (reboot/shutdown).</summary>
        public bool AllowPowerControl;

        public int CommandTimeoutSeconds = 60;

        public void SetPassword(string plain) { EncryptedPassword = Dpapi.Protect(plain); }
        public string GetPassword() { return Dpapi.Unprotect(EncryptedPassword); }

        public void SetKeyPassphrase(string plain) { EncryptedKeyPassphrase = Dpapi.Protect(plain); }
        public string GetKeyPassphrase() { return Dpapi.Unprotect(EncryptedKeyPassphrase); }

        public override string ToString()
        {
            return string.Format("{0} ({1}@{2}:{3})", Name, Username, Host, Port);
        }
    }

    internal static class Dpapi
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RpiSshMcp.v1");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return null;
            byte[] blob = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(blob);
        }

        public static string Unprotect(string encryptedBase64)
        {
            if (string.IsNullOrEmpty(encryptedBase64)) return null;
            try
            {
                byte[] plain = ProtectedData.Unprotect(
                    Convert.FromBase64String(encryptedBase64), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex)
            {
                Logger.Error("DPAPI unprotect failed (profile saved by another user/machine?)", ex);
                return null;
            }
        }
    }
}
