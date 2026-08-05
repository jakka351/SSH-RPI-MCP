using System;
using System.IO;
using System.Text;

namespace RpiSshMcp.Core
{
    /// <summary>
    /// Minimal thread-safe logger. Writes to %APPDATA%\RpiSshMcp\rpi-ssh-mcp.log and
    /// raises an event the GUI log tab subscribes to. In --mcp mode it additionally
    /// mirrors to stderr (stdout is reserved for JSON-RPC).
    /// </summary>
    public static class Logger
    {
        private static readonly object Gate = new object();
        private static string _logPath;

        public static bool MirrorToStdErr;

        public static event Action<string> LineLogged;

        public static string LogPath
        {
            get
            {
                if (_logPath == null)
                {
                    string dir = AppPaths.DataDir;
                    Directory.CreateDirectory(dir);
                    _logPath = Path.Combine(dir, "rpi-ssh-mcp.log");
                }
                return _logPath;
            }
        }

        public static void Info(string message) { Write("INFO ", message); }
        public static void Warn(string message) { Write("WARN ", message); }
        public static void Error(string message) { Write("ERROR", message); }
        public static void Error(string message, Exception ex) { Write("ERROR", message + " :: " + ex); }

        private static void Write(string level, string message)
        {
            string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}", DateTime.Now, level, message);
            lock (Gate)
            {
                try { File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8); }
                catch { /* never let logging take the app down */ }

                if (MirrorToStdErr)
                {
                    try { Console.Error.WriteLine(line); } catch { }
                }
            }

            var handler = LineLogged;
            if (handler != null)
            {
                try { handler(line); } catch { }
            }
        }
    }

    /// <summary>Well-known filesystem locations for the app.</summary>
    public static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "RpiSshMcp");
            }
        }

        public static string ProfilesPath
        {
            get { return Path.Combine(DataDir, "profiles.json"); }
        }
    }
}
