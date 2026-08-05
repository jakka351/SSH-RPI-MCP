using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using RpiSshMcp.Core;

namespace RpiSshMcp.Mcp
{
    /// <summary>
    /// MCP server over stdio: newline-delimited JSON-RPC 2.0, UTF-8.
    /// stdout carries protocol messages ONLY; all diagnostics go to stderr/log.
    /// Implements: initialize, ping, tools/list, tools/call.
    /// </summary>
    public static class McpServer
    {
        public const string ServerName = "rpi-ssh-mcp";
        public const string ServerVersion = "1.0.0";
        private const string DefaultProtocolVersion = "2024-11-05";

        private static readonly JavaScriptSerializer Json =
            new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static int Run(string profileName)
        {
            Logger.MirrorToStdErr = true;
            Logger.Info("MCP server starting (profile=" + (profileName ?? "<first>") + ")");

            ConnectionProfile profile = ProfileStore.Get(profileName);
            if (profile == null)
            {
                Logger.Error("No connection profile found. Launch the GUI once and save a profile" +
                             (profileName != null ? " named '" + profileName + "'." : "."));
                // Keep serving so the client gets a clean error per tool call instead of a dead server.
            }

            var tools = new McpTools(profile);

            using (var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
            using (var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" })
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    Dictionary<string, object> msg;
                    try
                    {
                        msg = Json.DeserializeObject(line) as Dictionary<string, object>;
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn("Unparseable message: " + ex.Message);
                        WriteMessage(writer, ErrorResponse(null, -32700, "Parse error"));
                        continue;
                    }
                    if (msg == null) continue;

                    object id = msg.ContainsKey("id") ? msg["id"] : null;
                    string method = msg.ContainsKey("method") ? msg["method"] as string : null;
                    var @params = msg.ContainsKey("params") ? msg["params"] as Dictionary<string, object> : null;

                    if (method == null) continue;              // a response, not a request - ignore
                    bool isNotification = !msg.ContainsKey("id");

                    try
                    {
                        switch (method)
                        {
                            case "initialize":
                                WriteMessage(writer, Response(id, HandleInitialize(@params)));
                                break;

                            case "notifications/initialized":
                            case "notifications/cancelled":
                            case "notifications/roots/list_changed":
                                break;                          // acknowledged silently

                            case "ping":
                                WriteMessage(writer, Response(id, new Dictionary<string, object>()));
                                break;

                            case "tools/list":
                                WriteMessage(writer, Response(id, new Dictionary<string, object>
                                {
                                    { "tools", tools.ListToolDescriptors() }
                                }));
                                break;

                            case "tools/call":
                                WriteMessage(writer, Response(id, HandleToolCall(tools, @params)));
                                break;

                            default:
                                if (!isNotification)
                                    WriteMessage(writer, ErrorResponse(id, -32601, "Method not found: " + method));
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("Handler failed for " + method, ex);
                        if (!isNotification)
                            WriteMessage(writer, ErrorResponse(id, -32603, "Internal error: " + ex.Message));
                    }
                }
            }

            tools.Dispose();
            Logger.Info("MCP server: stdin closed, shutting down");
            return 0;
        }

        private static Dictionary<string, object> HandleInitialize(Dictionary<string, object> p)
        {
            string clientVersion = null;
            if (p != null && p.ContainsKey("protocolVersion"))
                clientVersion = p["protocolVersion"] as string;

            return new Dictionary<string, object>
            {
                { "protocolVersion", string.IsNullOrEmpty(clientVersion) ? DefaultProtocolVersion : clientVersion },
                { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object>() } } },
                { "serverInfo", new Dictionary<string, object>
                    {
                        { "name", ServerName },
                        { "version", ServerVersion }
                    }
                },
                { "instructions",
                  "Tools for piloting a Raspberry Pi over SSH: run shell commands, control GPIO pins, " +
                  "read/write files, transfer files, manage services, capture camera photos, and query system state. " +
                  "The target Pi is configured in the RPI-SSH-MCP Mission Control GUI on this Windows machine." }
            };
        }

        private static Dictionary<string, object> HandleToolCall(McpTools tools, Dictionary<string, object> p)
        {
            string name = p != null && p.ContainsKey("name") ? p["name"] as string : null;
            var args = p != null && p.ContainsKey("arguments")
                ? p["arguments"] as Dictionary<string, object>
                : new Dictionary<string, object>();
            if (args == null) args = new Dictionary<string, object>();

            string text;
            bool isError;
            try
            {
                text = tools.Call(name, args);
                isError = false;
            }
            catch (Exception ex)
            {
                Logger.Error("Tool '" + name + "' failed", ex);
                text = "ERROR: " + ex.Message;
                isError = true;
            }

            return new Dictionary<string, object>
            {
                { "content", new List<object>
                    {
                        new Dictionary<string, object> { { "type", "text" }, { "text", text ?? "" } }
                    }
                },
                { "isError", isError }
            };
        }

        // ---------- JSON-RPC plumbing ----------

        private static Dictionary<string, object> Response(object id, object result)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" }, { "id", id }, { "result", result }
            };
        }

        private static Dictionary<string, object> ErrorResponse(object id, int code, string message)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" }, { "id", id },
                { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } }
            };
        }

        private static void WriteMessage(TextWriter writer, Dictionary<string, object> msg)
        {
            string json = Json.Serialize(msg);
            writer.WriteLine(json);   // AutoFlush=true, NewLine="\n"
        }
    }
}
