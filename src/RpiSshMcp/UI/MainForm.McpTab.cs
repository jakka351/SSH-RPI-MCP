using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using RpiSshMcp.Core;
using RpiSshMcp.Mcp;

namespace RpiSshMcp.UI
{
    public partial class MainForm
    {
        private TextBox _txtMcpCommand, _txtMcpJson, _txtMcpTest;
        private Button _btnSelfTest;

        private TabPage BuildMcpTab()
        {
            var page = new TabPage("MCP Server") { Padding = new Padding(8) };

            var lblIntro = new Label
            {
                Left = 10, Top = 10, Width = 930, Height = 34,
                Text = "This same EXE is the MCP server: it runs headless with \"--mcp\" and pilots the Pi over SSH using the " +
                       "saved profile. Register it with your MCP client using any option below, then restart the client."
            };

            var lblCmd = new Label { Left = 10, Top = 50, Width = 400, Text = "Option 1 - Claude Code (run in your project folder):" };
            _txtMcpCommand = new TextBox
            {
                Left = 10, Top = 70, Width = 830, ReadOnly = true, Font = Mono,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btnCopy = Btn("Copy", 848, 69, 92, delegate
            {
                if (_txtMcpCommand.Text.Length > 0) Clipboard.SetText(_txtMcpCommand.Text);
                SetStatus("Command copied to clipboard.");
            });
            btnCopy.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            var lblJson = new Label { Left = 10, Top = 102, Width = 500, Text = "Option 2 - drop a .mcp.json into a project folder:" };
            _txtMcpJson = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Left = 10, Top = 122, Width = 560, Height = 150, Font = Mono
            };
            var btnWriteJson = Btn("Write .mcp.json to folder...", 580, 122, 180, OnWriteMcpJson);
            var btnCopyJson = Btn("Copy JSON", 580, 154, 180, delegate
            {
                if (_txtMcpJson.Text.Length > 0) Clipboard.SetText(_txtMcpJson.Text);
                SetStatus(".mcp.json content copied.");
            });

            var btnDesktop = Btn("Option 3 - Install into Claude Desktop config", 580, 200, 280, OnInstallDesktop);
            var lblDesktop = new Label
            {
                Left = 580, Top = 232, Width = 360, Height = 40, ForeColor = System.Drawing.Color.DimGray,
                Text = "Merges into " + McpInstaller.ClaudeDesktopConfigPath + " (backup written)."
            };

            _btnSelfTest = Btn("Run MCP Self-Test", 10, 286, 150, OnSelfTest);
            var lblTest = new Label
            {
                Left = 170, Top = 291, Width = 700,
                Text = "Spawns this exe with --mcp, performs the initialize handshake and lists tools."
            };
            _txtMcpTest = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Left = 10, Top = 318, Width = 930, Height = 170, Font = Mono,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };

            page.Controls.Add(lblIntro);
            page.Controls.Add(lblCmd);
            page.Controls.Add(_txtMcpCommand);
            page.Controls.Add(btnCopy);
            page.Controls.Add(lblJson);
            page.Controls.Add(_txtMcpJson);
            page.Controls.Add(btnWriteJson);
            page.Controls.Add(btnCopyJson);
            page.Controls.Add(btnDesktop);
            page.Controls.Add(lblDesktop);
            page.Controls.Add(_btnSelfTest);
            page.Controls.Add(lblTest);
            page.Controls.Add(_txtMcpTest);
            return page;
        }

        private string CurrentProfileName()
        {
            if (_txtProfileName != null && _txtProfileName.Text.Trim().Length > 0)
                return _txtProfileName.Text.Trim();
            return "default";
        }

        private void RefreshMcpTab()
        {
            if (_txtMcpCommand == null) return;
            string profile = CurrentProfileName();
            _txtMcpCommand.Text = McpInstaller.ClaudeCodeCommand(profile);
            _txtMcpJson.Text = McpInstaller.McpJsonContent(profile).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }

        private void OnWriteMcpJson(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog
            {
                Description = "Choose the project folder where .mcp.json should be written"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string path = McpInstaller.WriteMcpJson(dlg.SelectedPath, CurrentProfileName());
                SetStatus("Wrote " + path);
                MessageBox.Show(this, "Wrote:\n" + path +
                    "\n\nOpen Claude Code in that folder and approve the 'rpi-pilot' server when prompted.",
                    "RPI-SSH-MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OnInstallDesktop(object sender, EventArgs e)
        {
            if (MessageBox.Show(this,
                    "Add the 'rpi-pilot' MCP server to Claude Desktop's configuration?\n\n" +
                    McpInstaller.ClaudeDesktopConfigPath + "\n\nA .bak backup is written first.",
                    "RPI-SSH-MCP", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            try
            {
                string path = McpInstaller.InstallToClaudeDesktop(CurrentProfileName());
                SetStatus("Installed into " + path);
                MessageBox.Show(this, "Done. Fully restart Claude Desktop to load the server.",
                    "RPI-SSH-MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed: " + ex.Message, "RPI-SSH-MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------- self test ----------

        private void OnSelfTest(object sender, EventArgs e)
        {
            _btnSelfTest.Enabled = false;
            _txtMcpTest.Text = "Starting " + McpInstaller.ExePath + " --mcp ..." + Environment.NewLine;
            string profile = CurrentProfileName();

            RunAsync("MCP self-test ...", delegate
            {
                var report = new StringBuilder();
                RunMcpSelfTest(profile, report);
                OnUi(delegate
                {
                    _txtMcpTest.Text = report.ToString()
                        .Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                });
            },
            delegate { _btnSelfTest.Enabled = true; });
        }

        private static void RunMcpSelfTest(string profileName, StringBuilder report)
        {
            var psi = new ProcessStartInfo
            {
                FileName = McpInstaller.ExePath,
                Arguments = "--mcp --profile \"" + profileName + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var responses = new List<string>();
            var gotAll = new ManualResetEvent(false);

            using (Process proc = Process.Start(psi))
            {
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev)
                {
                    if (ev.Data == null) return;
                    lock (responses)
                    {
                        responses.Add(ev.Data);
                        if (responses.Count >= 2) gotAll.Set();   // initialize + tools/list
                    }
                };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();   // drain stderr so the child never blocks

                var stdin = proc.StandardInput;
                stdin.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2024-11-05\",\"capabilities\":{},\"clientInfo\":{\"name\":\"self-test\",\"version\":\"1.0\"}}}");
                stdin.WriteLine("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
                stdin.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
                stdin.Flush();

                bool ok = gotAll.WaitOne(TimeSpan.FromSeconds(10));

                try { stdin.Close(); } catch { }
                if (!proc.WaitForExit(3000)) { try { proc.Kill(); } catch { } }

                if (!ok)
                {
                    report.AppendLine("FAILED: no complete handshake within 10s (" + responses.Count + " responses).");
                    lock (responses) foreach (string r in responses) report.AppendLine(r);
                    return;
                }

                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                lock (responses)
                {
                    foreach (string line in responses)
                    {
                        var msg = ser.DeserializeObject(line) as Dictionary<string, object>;
                        if (msg == null || !msg.ContainsKey("result")) continue;
                        var result = msg["result"] as Dictionary<string, object>;
                        if (result == null) continue;

                        if (result.ContainsKey("serverInfo"))
                        {
                            var si = result["serverInfo"] as Dictionary<string, object>;
                            report.AppendLine("initialize OK  -> server: " +
                                (si != null ? si["name"] + " v" + si["version"] : "?") +
                                ", protocol " + result["protocolVersion"]);
                        }
                        else if (result.ContainsKey("tools"))
                        {
                            var tools = result["tools"] as object[];
                            report.AppendLine("tools/list OK  -> " + (tools == null ? 0 : tools.Length) + " tools:");
                            if (tools != null)
                                foreach (object t in tools)
                                {
                                    var td = t as Dictionary<string, object>;
                                    if (td != null) report.AppendLine("   - " + td["name"]);
                                }
                        }
                    }
                }
                report.AppendLine();
                report.AppendLine("Self-test PASSED. The MCP server is ready for profile '" + profileName + "'.");
                report.AppendLine("Note: tools connect to the Pi lazily on first tools/call.");
            }
        }
    }
}
