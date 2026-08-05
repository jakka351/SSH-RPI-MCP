using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using RpiSshMcp.Core;

namespace RpiSshMcp.Mcp
{
    /// <summary>
    /// Helpers to register this exe as an MCP server with Claude Code / Claude Desktop.
    /// </summary>
    public static class McpInstaller
    {
        public const string DefaultServerKey = "rpi-pilot";

        public static string ExePath
        {
            get { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        }

        public static List<string> BuildArgs(string profileName)
        {
            var args = new List<string> { "--mcp" };
            if (!string.IsNullOrEmpty(profileName))
            {
                args.Add("--profile");
                args.Add(profileName);
            }
            return args;
        }

        /// <summary>The one-liner for Claude Code CLI users.</summary>
        public static string ClaudeCodeCommand(string profileName)
        {
            var sb = new StringBuilder();
            sb.Append("claude mcp add ").Append(DefaultServerKey).Append(" -- \"").Append(ExePath).Append("\" --mcp");
            if (!string.IsNullOrEmpty(profileName))
                sb.Append(" --profile ").Append(profileName);
            return sb.ToString();
        }

        private static Dictionary<string, object> ServerEntry(string profileName)
        {
            return new Dictionary<string, object>
            {
                { "command", ExePath },
                { "args", BuildArgs(profileName) }
            };
        }

        /// <summary>Pretty .mcp.json content for a project directory.</summary>
        public static string McpJsonContent(string profileName)
        {
            var root = new Dictionary<string, object>
            {
                { "mcpServers", new Dictionary<string, object>
                    { { DefaultServerKey, ServerEntry(profileName) } } }
            };
            return PrettyPrint(new JavaScriptSerializer().Serialize(root));
        }

        /// <summary>Write .mcp.json into a chosen project folder.</summary>
        public static string WriteMcpJson(string folder, string profileName)
        {
            string path = Path.Combine(folder, ".mcp.json");
            File.WriteAllText(path, McpJsonContent(profileName), new UTF8Encoding(false));
            Logger.Info("Wrote " + path);
            return path;
        }

        public static string ClaudeDesktopConfigPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Claude", "claude_desktop_config.json");
            }
        }

        /// <summary>
        /// Merge our server entry into claude_desktop_config.json (backs up the original).
        /// Returns the config path written.
        /// </summary>
        public static string InstallToClaudeDesktop(string profileName)
        {
            string path = ClaudeDesktopConfigPath;
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

            Dictionary<string, object> root = null;
            if (File.Exists(path))
            {
                File.Copy(path, path + ".bak", true);
                try { root = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>; }
                catch { root = null; }
            }
            if (root == null) root = new Dictionary<string, object>();

            Dictionary<string, object> servers = null;
            object existing;
            if (root.TryGetValue("mcpServers", out existing))
                servers = existing as Dictionary<string, object>;
            if (servers == null) servers = new Dictionary<string, object>();

            servers[DefaultServerKey] = ServerEntry(profileName);
            root["mcpServers"] = servers;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, PrettyPrint(ser.Serialize(root)), new UTF8Encoding(false));
            Logger.Info("Merged MCP server into " + path);
            return path;
        }

        /// <summary>
        /// Tiny JSON pretty printer (JavaScriptSerializer emits compact JSON only).
        /// String-aware; good enough for config files we generate ourselves.
        /// </summary>
        public static string PrettyPrint(string json)
        {
            var sb = new StringBuilder();
            int indent = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); }
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inString = true; sb.Append(c); break;
                    case '{': case '[':
                        sb.Append(c);
                        // empty object/array stays inline
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        { sb.Append(json[++i]); }
                        else { indent++; sb.AppendLine(); sb.Append(new string(' ', indent * 2)); }
                        break;
                    case '}': case ']':
                        indent--; sb.AppendLine(); sb.Append(new string(' ', indent * 2)); sb.Append(c);
                        break;
                    case ',':
                        sb.Append(c); sb.AppendLine(); sb.Append(new string(' ', indent * 2));
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(c)) sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
