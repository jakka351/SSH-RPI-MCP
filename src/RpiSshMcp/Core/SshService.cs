using System;
using System.IO;
using System.Text;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace RpiSshMcp.Core
{
    public class CommandResult
    {
        public int ExitCode = -1;
        public string StdOut = "";
        public string StdErr = "";
        public bool TimedOut;

        public bool Success { get { return !TimedOut && ExitCode == 0; } }
    }

    /// <summary>
    /// Thin, thread-safe wrapper around SSH.NET. One SshService = one Pi.
    /// Commands are serialized through a lock; SFTP gets its own session on demand.
    /// </summary>
    public class SshService : IDisposable
    {
        private readonly object _gate = new object();
        private SshClient _ssh;
        private SftpClient _sftp;
        private ConnectionProfile _profile;

        public string LastHostKeyFingerprint { get; private set; }

        public bool IsConnected
        {
            get { lock (_gate) { return _ssh != null && _ssh.IsConnected; } }
        }

        public ConnectionProfile Profile { get { return _profile; } }

        public void Connect(ConnectionProfile profile)
        {
            lock (_gate)
            {
                DisconnectLocked();
                _profile = profile;

                ConnectionInfo info = BuildConnectionInfo(profile);
                info.Timeout = TimeSpan.FromSeconds(15);

                var ssh = new SshClient(info);
                ssh.HostKeyReceived += OnHostKey;
                ssh.KeepAliveInterval = TimeSpan.FromSeconds(15);
                ssh.Connect();
                _ssh = ssh;
                Logger.Info(string.Format("SSH connected to {0}@{1}:{2} (hostkey {3})",
                    profile.Username, profile.Host, profile.Port, LastHostKeyFingerprint ?? "?"));
            }
        }

        private void OnHostKey(object sender, HostKeyEventArgs e)
        {
            // Trust-on-first-use tool: accept and log the fingerprint so the user can verify.
            try
            {
                var sb = new StringBuilder();
                foreach (byte b in e.FingerPrint) { if (sb.Length > 0) sb.Append(':'); sb.Append(b.ToString("x2")); }
                LastHostKeyFingerprint = e.HostKeyName + " " + sb;
            }
            catch { LastHostKeyFingerprint = e.HostKeyName; }
            e.CanTrust = true;
        }

        private static ConnectionInfo BuildConnectionInfo(ConnectionProfile p)
        {
            AuthenticationMethod auth;
            if (string.Equals(p.AuthMethod, "key", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(p.PrivateKeyPath) || !File.Exists(p.PrivateKeyPath))
                    throw new FileNotFoundException("Private key file not found: " + p.PrivateKeyPath);

                string pass = p.GetKeyPassphrase();
                PrivateKeyFile key = string.IsNullOrEmpty(pass)
                    ? new PrivateKeyFile(p.PrivateKeyPath)
                    : new PrivateKeyFile(p.PrivateKeyPath, pass);
                auth = new PrivateKeyAuthenticationMethod(p.Username, new[] { key });
            }
            else
            {
                auth = new PasswordAuthenticationMethod(p.Username, p.GetPassword() ?? "");
            }
            return new ConnectionInfo(p.Host, p.Port, p.Username, auth);
        }

        /// <summary>Reconnect with the current profile if the link dropped.</summary>
        public void EnsureConnected()
        {
            lock (_gate)
            {
                if (_ssh != null && _ssh.IsConnected) return;
                if (_profile == null) throw new InvalidOperationException("No connection profile set.");
            }
            Logger.Warn("SSH link down - reconnecting");
            Connect(_profile);
        }

        /// <summary>
        /// Run a command, optionally streaming stdout chunks to <paramref name="onOutput"/>
        /// while it executes (used by the setup wizard for live apt output).
        /// </summary>
        public CommandResult RunCommand(string command, int timeoutSeconds = 0, Action<string> onOutput = null)
        {
            EnsureConnected();
            lock (_gate)
            {
                if (timeoutSeconds <= 0)
                    timeoutSeconds = _profile != null ? _profile.CommandTimeoutSeconds : 60;

                var result = new CommandResult();
                using (SshCommand cmd = _ssh.CreateCommand(command))
                {
                    cmd.CommandTimeout = TimeSpan.FromSeconds(timeoutSeconds + 5);
                    IAsyncResult async = cmd.BeginExecute();

                    var stdout = new StringBuilder();
                    var buffer = new byte[8192];
                    DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
                    Stream outStream = cmd.OutputStream;

                    while (!async.IsCompleted)
                    {
                        DrainStream(outStream, buffer, stdout, onOutput);
                        if (DateTime.UtcNow > deadline)
                        {
                            result.TimedOut = true;
                            try { cmd.CancelAsync(); } catch { }
                            break;
                        }
                        Thread.Sleep(50);
                    }

                    if (!result.TimedOut)
                    {
                        try { cmd.EndExecute(async); }
                        catch (Exception ex) { Logger.Warn("EndExecute: " + ex.Message); }
                    }

                    DrainStream(outStream, buffer, stdout, onOutput);

                    result.StdOut = stdout.ToString();
                    result.StdErr = cmd.Error ?? "";
                    result.ExitCode = cmd.ExitStatus.HasValue ? cmd.ExitStatus.Value : (result.TimedOut ? -1 : 0);
                }
                return result;
            }
        }

        private static void DrainStream(Stream stream, byte[] buffer, StringBuilder sink, Action<string> onOutput)
        {
            try
            {
                while (stream != null && stream.CanRead && stream.Length > 0)
                {
                    int n = stream.Read(buffer, 0, buffer.Length);
                    if (n <= 0) break;
                    string chunk = Encoding.UTF8.GetString(buffer, 0, n);
                    sink.Append(chunk);
                    if (onOutput != null) onOutput(chunk);
                }
            }
            catch { /* stream may close as the command finishes */ }
        }

        // ---------- SFTP ----------

        private SftpClient Sftp()
        {
            // caller must hold _gate
            if (_sftp != null && _sftp.IsConnected) return _sftp;
            if (_sftp != null) { try { _sftp.Dispose(); } catch { } }

            ConnectionInfo info = BuildConnectionInfo(_profile);
            info.Timeout = TimeSpan.FromSeconds(15);
            _sftp = new SftpClient(info);
            _sftp.Connect();
            return _sftp;
        }

        public void UploadFile(string localPath, string remotePath)
        {
            EnsureConnected();
            lock (_gate)
            {
                using (var fs = File.OpenRead(localPath))
                    Sftp().UploadFile(fs, remotePath, true);
            }
        }

        public void DownloadFile(string remotePath, string localPath)
        {
            EnsureConnected();
            lock (_gate)
            {
                string dir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (var fs = File.Create(localPath))
                    Sftp().DownloadFile(remotePath, fs);
            }
        }

        public string ReadTextFile(string remotePath, int maxBytes = 262144)
        {
            EnsureConnected();
            lock (_gate)
            {
                using (Stream s = Sftp().OpenRead(remotePath))
                {
                    var buffer = new byte[Math.Min(maxBytes, 4 * 1024 * 1024)];
                    int total = 0, n;
                    while (total < buffer.Length &&
                           (n = s.Read(buffer, total, buffer.Length - total)) > 0)
                        total += n;
                    string text = Encoding.UTF8.GetString(buffer, 0, total);
                    if (total == buffer.Length && s.Length > total)
                        text += "\n... [truncated at " + total + " bytes of " + s.Length + "]";
                    return text;
                }
            }
        }

        public void WriteTextFile(string remotePath, string content, bool append)
        {
            EnsureConnected();
            lock (_gate)
            {
                var sftp = Sftp();
                byte[] bytes = Encoding.UTF8.GetBytes(content ?? "");
                using (Stream s = append && sftp.Exists(remotePath)
                    ? sftp.Open(remotePath, FileMode.Append, FileAccess.Write)
                    : sftp.Open(remotePath, FileMode.Create, FileAccess.Write))
                {
                    s.Write(bytes, 0, bytes.Length);
                }
            }
        }

        public void Disconnect()
        {
            lock (_gate) { DisconnectLocked(); }
        }

        private void DisconnectLocked()
        {
            if (_sftp != null) { try { _sftp.Dispose(); } catch { } _sftp = null; }
            if (_ssh != null) { try { _ssh.Dispose(); } catch { } _ssh = null; }
        }

        public void Dispose() { Disconnect(); }
    }
}
