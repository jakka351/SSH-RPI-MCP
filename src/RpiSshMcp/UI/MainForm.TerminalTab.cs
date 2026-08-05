using System;
using System.Windows.Forms;
using RpiSshMcp.Core;

namespace RpiSshMcp.UI
{
    public partial class MainForm
    {
        private TextBox _txtCommand, _txtTerminal;
        private Button _btnSend;

        private TabPage BuildTerminalTab()
        {
            var page = new TabPage("Terminal") { Padding = new Padding(8) };

            _txtTerminal = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Left = 10, Top = 10, Width = 930, Height = 400, Font = Mono,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Text = "Quick command console (one-shot SSH exec, not a PTY)." + Environment.NewLine
            };

            _txtCommand = new TextBox
            {
                Left = 10, Top = 420, Width = 840, Font = Mono,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtCommand.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    OnSendCommand(s, EventArgs.Empty);
                }
            };

            _btnSend = Btn("Send", 858, 419, 82, OnSendCommand);
            _btnSend.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            // quick actions
            int qx = 10;
            string[][] quick =
            {
                new[] { "CPU temp", "vcgencmd measure_temp 2>/dev/null || cat /sys/class/thermal/thermal_zone0/temp" },
                new[] { "Uptime", "uptime" },
                new[] { "Disk", "df -h /" },
                new[] { "Memory", "free -h" },
                new[] { "Kernel", "uname -a" },
                new[] { "GPIO map", "command -v raspi-gpio >/dev/null 2>&1 && raspi-gpio get || pinctrl get" }
            };
            foreach (string[] q in quick)
            {
                string cmd = q[1];
                var b = Btn(q[0], qx, 452, 90, delegate { _txtCommand.Text = cmd; OnSendCommand(null, EventArgs.Empty); });
                b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                page.Controls.Add(b);
                qx += 96;
            }

            page.Controls.Add(_txtTerminal);
            page.Controls.Add(_txtCommand);
            page.Controls.Add(_btnSend);
            return page;
        }

        private void OnSendCommand(object sender, EventArgs e)
        {
            string cmd = _txtCommand.Text.Trim();
            if (cmd.Length == 0) return;

            if (!_ssh.IsConnected)
            {
                MessageBox.Show(this, "Connect to the Pi first (Connection tab > Test Connection).",
                    "RPI-SSH-MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _txtCommand.Clear();
            _txtTerminal.AppendText(Environment.NewLine + "$ " + cmd + Environment.NewLine);
            _btnSend.Enabled = false;

            RunAsync("Running: " + cmd, delegate
            {
                CommandResult r = _ssh.RunCommand(cmd, 0, delegate(string chunk)
                {
                    OnUi(delegate
                    {
                        _txtTerminal.AppendText(chunk.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
                    });
                });
                OnUi(delegate
                {
                    if (!string.IsNullOrEmpty(r.StdErr))
                        _txtTerminal.AppendText(Environment.NewLine + "[stderr] " +
                            r.StdErr.TrimEnd().Replace("\n", Environment.NewLine + "[stderr] ") + Environment.NewLine);
                    if (r.ExitCode != 0 || r.TimedOut)
                        _txtTerminal.AppendText("[exit " + r.ExitCode + (r.TimedOut ? ", TIMED OUT" : "") + "]" + Environment.NewLine);
                });
            },
            delegate { _btnSend.Enabled = true; _txtCommand.Focus(); });
        }
    }
}
