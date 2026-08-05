using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using RpiSshMcp.Core;

namespace RpiSshMcp.Mcp
{
    /// <summary>
    /// The MCP tool catalog and dispatcher. Each tool translates a JSON argument
    /// dictionary into SSH/SFTP operations against the configured Raspberry Pi.
    /// </summary>
    public class McpTools : IDisposable
    {
        private readonly ConnectionProfile _profile;
        private readonly SshService _ssh = new SshService();

        private static readonly Regex SafeName = new Regex("^[A-Za-z0-9_.@:-]+$");

        public McpTools(ConnectionProfile profile)
        {
            _profile = profile;
        }

        private SshService Ssh()
        {
            if (_profile == null)
                throw new InvalidOperationException(
                    "No connection profile configured. Open RPI-SSH-MCP Mission Control, " +
                    "enter the Pi's host/user/credentials and click 'Save Profile'.");
            if (!_ssh.IsConnected)
                _ssh.Connect(_profile);
            return _ssh;
        }

        // ---------------- tool descriptors ----------------

        public List<object> ListToolDescriptors()
        {
            var tools = new List<object>();

            tools.Add(Tool("run_command",
                "Run a shell command on the Raspberry Pi over SSH. Returns exit code, stdout and stderr. " +
                "Multi-line scripts are allowed.",
                Schema(Props(
                    P("command", "string", "Shell command or script to execute"),
                    P("timeout_seconds", "integer", "Max seconds to wait (default 60, max 600)")
                ), "command")));

            tools.Add(Tool("system_info",
                "Report Pi model, OS, kernel, hostname, uptime, CPU temperature, throttling state, memory and disk usage.",
                Schema(Props(), null)));

            tools.Add(Tool("gpio",
                "Control a BCM GPIO pin (uses raspi-gpio, falls back to pinctrl on Pi 5). " +
                "action=read reports level/function; action=write drives an output pin high or low; " +
                "action=mode sets pin function/pull (ip, op, a0-a5, pu, pd, pn).",
                Schema(Props(
                    P("action", "string", "read | write | mode", new[] { "read", "write", "mode" }),
                    P("pin", "integer", "BCM pin number (0-27)"),
                    P("state", "string", "For write: high | low", new[] { "high", "low" }),
                    P("mode", "string", "For mode: ip, op, a0-a5, pu, pd or pn")
                ), "action", "pin")));

            tools.Add(Tool("read_file",
                "Read a text file from the Pi via SFTP (UTF-8, truncated past max_bytes).",
                Schema(Props(
                    P("path", "string", "Absolute path on the Pi"),
                    P("max_bytes", "integer", "Read limit (default 262144)")
                ), "path")));

            tools.Add(Tool("write_file",
                "Write (or append) a UTF-8 text file on the Pi via SFTP.",
                Schema(Props(
                    P("path", "string", "Absolute path on the Pi"),
                    P("content", "string", "File content"),
                    P("append", "boolean", "Append instead of overwrite (default false)")
                ), "path", "content")));

            tools.Add(Tool("push_file",
                "Upload a file from this Windows machine to the Pi via SFTP.",
                Schema(Props(
                    P("local_path", "string", "Path on the Windows machine"),
                    P("remote_path", "string", "Destination path on the Pi")
                ), "local_path", "remote_path")));

            tools.Add(Tool("pull_file",
                "Download a file from the Pi to this Windows machine via SFTP.",
                Schema(Props(
                    P("remote_path", "string", "Path on the Pi"),
                    P("local_path", "string", "Destination path on the Windows machine")
                ), "remote_path", "local_path")));

            tools.Add(Tool("list_dir",
                "List a directory on the Pi (ls -la).",
                Schema(Props(
                    P("path", "string", "Directory path (default: home)")
                ), null)));

            tools.Add(Tool("service_control",
                "Manage a systemd service on the Pi: status, start, stop, restart, enable, disable.",
                Schema(Props(
                    P("service", "string", "Service name, e.g. pigpiod or ssh"),
                    P("action", "string", "status | start | stop | restart | enable | disable",
                        new[] { "status", "start", "stop", "restart", "enable", "disable" })
                ), "service", "action")));

            tools.Add(Tool("process_list",
                "Show the top processes on the Pi sorted by CPU usage.",
                Schema(Props(
                    P("count", "integer", "How many processes (default 15)")
                ), null)));

            tools.Add(Tool("network_info",
                "Report the Pi's network interfaces, IP addresses, Wi-Fi SSID, default route and DNS.",
                Schema(Props(), null)));

            tools.Add(Tool("capture_photo",
                "Take a photo with the Pi camera (libcamera/rpicam/raspistill) and download it to this Windows machine. " +
                "Returns the local file path.",
                Schema(Props(
                    P("local_path", "string", "Where to save the JPEG on Windows (default: Pictures folder)"),
                    P("width", "integer", "Image width (default 1640)"),
                    P("height", "integer", "Image height (default 1232)")
                ), null)));

            tools.Add(Tool("power",
                "Reboot or shut down the Pi. Only permitted when 'Allow power control' is enabled in the profile.",
                Schema(Props(
                    P("action", "string", "reboot | shutdown", new[] { "reboot", "shutdown" })
                ), "action")));

            return tools;
        }

        // ---------------- dispatch ----------------

        public string Call(string name, Dictionary<string, object> args)
        {
            Logger.Info("tools/call " + name);
            switch (name)
            {
                case "run_command": return RunCommand(args);
                case "system_info": return SystemInfo();
                case "gpio": return Gpio(args);
                case "read_file": return Ssh().ReadTextFile(Req(args, "path"), GetInt(args, "max_bytes", 262144));
                case "write_file": return WriteFile(args);
                case "push_file": return PushFile(args);
                case "pull_file": return PullFile(args);
                case "list_dir": return Exec("ls -la " + Quote(GetString(args, "path", "~")), 30);
                case "service_control": return ServiceControl(args);
                case "process_list": return Exec("ps aux --sort=-%cpu | head -n " + (GetInt(args, "count", 15) + 1), 30);
                case "network_info": return NetworkInfo();
                case "capture_photo": return CapturePhoto(args);
                case "power": return Power(args);
                default: throw new ArgumentException("Unknown tool: " + name);
            }
        }

        // ---------------- tool implementations ----------------

        private string RunCommand(Dictionary<string, object> args)
        {
            string command = Req(args, "command");
            int timeout = Clamp(GetInt(args, "timeout_seconds", 60), 1, 600);
            CommandResult r = Ssh().RunCommand(command, timeout);
            return FormatResult(r);
        }

        private string SystemInfo()
        {
            string script = string.Join("\n", new[]
            {
                "echo \"MODEL: $(tr -d '\\0' < /proc/device-tree/model 2>/dev/null)\"",
                "echo \"OS: $(. /etc/os-release 2>/dev/null; echo $PRETTY_NAME)\"",
                "echo \"KERNEL: $(uname -r) ($(uname -m))\"",
                "echo \"HOSTNAME: $(hostname)\"",
                "echo \"UPTIME: $(uptime -p 2>/dev/null || uptime)\"",
                "echo \"CPU_TEMP: $(vcgencmd measure_temp 2>/dev/null || awk '{printf \"%.1f C\", $1/1000}' /sys/class/thermal/thermal_zone0/temp 2>/dev/null)\"",
                "echo \"THROTTLED: $(vcgencmd get_throttled 2>/dev/null || echo n/a)\"",
                "echo; echo '--- memory ---'; free -h",
                "echo; echo '--- disk ---'; df -h /"
            });
            return Exec(script, 30);
        }

        private string Gpio(Dictionary<string, object> args)
        {
            string action = Req(args, "action").ToLowerInvariant();
            int pin = GetInt(args, "pin", -1);
            if (pin < 0 || pin > 27) throw new ArgumentException("pin must be a BCM number 0-27");

            string gpioArgs;
            switch (action)
            {
                case "read":
                    gpioArgs = "get " + pin;
                    break;
                case "write":
                    string state = GetString(args, "state", "").ToLowerInvariant();
                    if (state != "high" && state != "low")
                        throw new ArgumentException("state must be 'high' or 'low' for action=write");
                    gpioArgs = "set " + pin + " op " + (state == "high" ? "dh" : "dl");
                    break;
                case "mode":
                    string mode = GetString(args, "mode", "").ToLowerInvariant();
                    if (!Regex.IsMatch(mode, "^(ip|op|a[0-5]|pu|pd|pn)$"))
                        throw new ArgumentException("mode must be one of: ip, op, a0-a5, pu, pd, pn");
                    gpioArgs = "set " + pin + " " + mode;
                    break;
                default:
                    throw new ArgumentException("action must be read, write or mode");
            }

            string cmd = "if command -v raspi-gpio >/dev/null 2>&1; then raspi-gpio " + gpioArgs +
                         "; else pinctrl " + gpioArgs + "; fi";
            CommandResult r = Ssh().RunCommand(cmd, 15);
            if (!r.Success) return FormatResult(r);
            string output = r.StdOut.Trim();
            return output.Length > 0 ? output : "OK: gpio " + gpioArgs;
        }

        private string WriteFile(Dictionary<string, object> args)
        {
            string path = Req(args, "path");
            string content = Req(args, "content");
            bool append = GetBool(args, "append", false);
            Ssh().WriteTextFile(path, content, append);
            return "OK: " + (append ? "appended " : "wrote ") + content.Length + " chars to " + path;
        }

        private string PushFile(Dictionary<string, object> args)
        {
            string local = Req(args, "local_path");
            string remote = Req(args, "remote_path");
            if (!File.Exists(local)) throw new FileNotFoundException("Local file not found: " + local);
            Ssh().UploadFile(local, remote);
            long size = new FileInfo(local).Length;
            return "OK: uploaded " + local + " -> " + remote + " (" + size + " bytes)";
        }

        private string PullFile(Dictionary<string, object> args)
        {
            string remote = Req(args, "remote_path");
            string local = Req(args, "local_path");
            Ssh().DownloadFile(remote, local);
            long size = new FileInfo(local).Length;
            return "OK: downloaded " + remote + " -> " + local + " (" + size + " bytes)";
        }

        private string ServiceControl(Dictionary<string, object> args)
        {
            string service = Req(args, "service");
            string action = Req(args, "action").ToLowerInvariant();
            if (!SafeName.IsMatch(service)) throw new ArgumentException("Invalid service name");

            string cmd;
            switch (action)
            {
                case "status":
                    cmd = "systemctl status " + Quote(service) + " --no-pager -l | head -n 25";
                    break;
                case "start": case "stop": case "restart": case "enable": case "disable":
                    cmd = "sudo systemctl " + action + " " + Quote(service) +
                          " && echo OK: " + action + " " + service;
                    break;
                default:
                    throw new ArgumentException("action must be status/start/stop/restart/enable/disable");
            }
            return Exec(cmd, 60);
        }

        private string NetworkInfo()
        {
            string script = string.Join("\n", new[]
            {
                "echo '--- interfaces ---'; ip -brief addr 2>/dev/null || ifconfig",
                "echo; echo \"WIFI SSID: $(iwgetid -r 2>/dev/null || echo n/a)\"",
                "echo; echo '--- default route ---'; ip route show default 2>/dev/null",
                "echo; echo '--- dns ---'; grep nameserver /etc/resolv.conf 2>/dev/null || echo n/a"
            });
            return Exec(script, 30);
        }

        private string CapturePhoto(Dictionary<string, object> args)
        {
            int width = Clamp(GetInt(args, "width", 1640), 64, 4656);
            int height = Clamp(GetInt(args, "height", 1232), 64, 3496);
            string local = GetString(args, "local_path", null);
            if (string.IsNullOrEmpty(local))
            {
                local = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    "rpi_photo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jpg");
            }

            string remote = "/tmp/rpi_ssh_mcp_photo.jpg";
            string size = " --width " + width + " --height " + height;
            string cmd =
                "rm -f " + remote + "; " +
                "if command -v rpicam-still >/dev/null 2>&1; then rpicam-still -n -t 1200 -o " + remote + size + "; " +
                "elif command -v libcamera-still >/dev/null 2>&1; then libcamera-still -n -t 1200 -o " + remote + size + "; " +
                "elif command -v raspistill >/dev/null 2>&1; then raspistill -t 1200 -o " + remote + " -w " + width + " -h " + height + "; " +
                "else echo 'NO_CAMERA_TOOL'; exit 9; fi";

            CommandResult r = Ssh().RunCommand(cmd, 45);
            if (r.StdOut.Contains("NO_CAMERA_TOOL"))
                throw new InvalidOperationException(
                    "No camera tool found on the Pi. Run the Setup Wizard task 'Install camera stack'.");
            if (!r.Success)
                return "Camera capture failed:\n" + FormatResult(r);

            Ssh().DownloadFile(remote, local);
            Ssh().RunCommand("rm -f " + remote, 10);
            return "OK: photo saved to " + local + " (" + new FileInfo(local).Length + " bytes, " +
                   width + "x" + height + ")";
        }

        private string Power(Dictionary<string, object> args)
        {
            if (_profile == null || !_profile.AllowPowerControl)
                throw new InvalidOperationException(
                    "Power control is disabled for this profile. Enable 'Allow power control (reboot/shutdown)' " +
                    "in Mission Control and save the profile.");

            string action = Req(args, "action").ToLowerInvariant();
            string cmd;
            if (action == "reboot") cmd = "sudo nohup sh -c 'sleep 1; reboot' >/dev/null 2>&1 & echo OK: rebooting";
            else if (action == "shutdown") cmd = "sudo nohup sh -c 'sleep 1; poweroff' >/dev/null 2>&1 & echo OK: shutting down";
            else throw new ArgumentException("action must be 'reboot' or 'shutdown'");

            CommandResult r = Ssh().RunCommand(cmd, 10);
            return r.StdOut.Trim().Length > 0 ? r.StdOut.Trim() : "OK: " + action + " issued";
        }

        // ---------------- helpers ----------------

        private string Exec(string command, int timeoutSeconds)
        {
            CommandResult r = Ssh().RunCommand(command, timeoutSeconds);
            return FormatResult(r);
        }

        private static string FormatResult(CommandResult r)
        {
            var parts = new List<string>();
            if (r.TimedOut) parts.Add("[TIMED OUT]");
            parts.Add("exit code: " + r.ExitCode);
            string stdout = (r.StdOut ?? "").TrimEnd();
            string stderr = (r.StdErr ?? "").TrimEnd();
            parts.Add(stdout.Length > 0 ? stdout : "(no stdout)");
            if (stderr.Length > 0) parts.Add("--- stderr ---\n" + stderr);
            return string.Join("\n", parts);
        }

        private static string Quote(string arg)
        {
            return "'" + (arg ?? "").Replace("'", "'\\''") + "'";
        }

        private static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static string Req(Dictionary<string, object> args, string key)
        {
            string v = GetString(args, key, null);
            if (string.IsNullOrEmpty(v)) throw new ArgumentException("Missing required argument: " + key);
            return v;
        }

        private static string GetString(Dictionary<string, object> args, string key, string fallback)
        {
            object v;
            if (args != null && args.TryGetValue(key, out v) && v != null) return v.ToString();
            return fallback;
        }

        private static int GetInt(Dictionary<string, object> args, string key, int fallback)
        {
            object v;
            if (args != null && args.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> args, string key, bool fallback)
        {
            object v;
            if (args != null && args.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool parsed;
                if (bool.TryParse(v.ToString(), out parsed)) return parsed;
            }
            return fallback;
        }

        // ---------------- schema builders ----------------

        private static Dictionary<string, object> Tool(string name, string description, Dictionary<string, object> schema)
        {
            return new Dictionary<string, object>
            {
                { "name", name }, { "description", description }, { "inputSchema", schema }
            };
        }

        private static Dictionary<string, object> Schema(Dictionary<string, object> properties, params string[] required)
        {
            var s = new Dictionary<string, object>
            {
                { "type", "object" }, { "properties", properties }
            };
            var req = new List<string>();
            if (required != null)
                foreach (string r in required) if (!string.IsNullOrEmpty(r)) req.Add(r);
            if (req.Count > 0) s["required"] = req;
            return s;
        }

        private static Dictionary<string, object> Props(params KeyValuePair<string, object>[] props)
        {
            var d = new Dictionary<string, object>();
            foreach (var p in props) d[p.Key] = p.Value;
            return d;
        }

        private static KeyValuePair<string, object> P(string name, string type, string description, string[] enumValues = null)
        {
            var d = new Dictionary<string, object> { { "type", type }, { "description", description } };
            if (enumValues != null) d["enum"] = new List<string>(enumValues);
            return new KeyValuePair<string, object>(name, d);
        }

        public void Dispose()
        {
            _ssh.Dispose();
        }
    }
}
