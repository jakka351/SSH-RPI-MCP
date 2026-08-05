using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using RpiSshMcp.Core;

namespace RpiSshMcp.UI
{
    /// <summary>
    /// RPI-SSH-MCP Mission Control. Core shell: tab host, status strip, log tab,
    /// shared SSH state and async helpers. Tabs live in the other partials.
    /// </summary>
    public partial class MainForm : Form
    {
        private readonly SshService _ssh = new SshService();

        private TabControl _tabs;
        private StatusStrip _status;
        private ToolStripStatusLabel _statusLabel;
        private ToolStripStatusLabel _connLabel;
        private TextBox _txtLog;

        private static readonly Font Mono = new Font("Consolas", 9f);

        public MainForm()
        {
            Text = "RPI-SSH-MCP Mission Control";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(980, 660);
            MinimumSize = new Size(900, 600);

            _tabs = new TabControl { Dock = DockStyle.Fill };
            _tabs.TabPages.Add(BuildConnectionTab());
            _tabs.TabPages.Add(BuildSetupTab());
            _tabs.TabPages.Add(BuildTerminalTab());
            _tabs.TabPages.Add(BuildMcpTab());
            _tabs.TabPages.Add(BuildLogTab());

            _status = new StatusStrip();
            _statusLabel = new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _connLabel = new ToolStripStatusLabel("● Disconnected") { ForeColor = Color.Firebrick };
            _status.Items.Add(_statusLabel);
            _status.Items.Add(_connLabel);

            Controls.Add(_tabs);
            Controls.Add(_status);

            Logger.LineLogged += OnLogLine;
            FormClosed += delegate
            {
                Logger.LineLogged -= OnLogLine;
                _ssh.Dispose();
            };

            Logger.Info("Mission Control started");
            LoadProfilesIntoUi();
        }

        // ---------- log tab ----------

        private TabPage BuildLogTab()
        {
            var page = new TabPage("Log");
            _txtLog = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Dock = DockStyle.Fill,
                Font = Mono
            };
            page.Controls.Add(_txtLog);
            return page;
        }

        private void OnLogLine(string line)
        {
            OnUi(delegate
            {
                if (_txtLog == null || _txtLog.IsDisposed) return;
                _txtLog.AppendText(line + Environment.NewLine);
            });
        }

        // ---------- shared helpers ----------

        private void OnUi(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (ObjectDisposedException) { }
        }

        private void SetStatus(string text)
        {
            OnUi(delegate { _statusLabel.Text = text; });
        }

        private void SetConnected(bool connected, string detail)
        {
            OnUi(delegate
            {
                _connLabel.Text = connected ? "● Connected " + detail : "● Disconnected";
                _connLabel.ForeColor = connected ? Color.Green : Color.Firebrick;
            });
        }

        /// <summary>Run SSH work off the UI thread with status + error handling.</summary>
        private void RunAsync(string busyText, Action work, Action onDone = null)
        {
            SetStatus(busyText);
            Task.Run(delegate
            {
                try
                {
                    work();
                    SetStatus("Ready");
                }
                catch (Exception ex)
                {
                    Logger.Error(busyText + " failed", ex);
                    SetStatus("Error: " + ex.Message);
                    OnUi(delegate
                    {
                        MessageBox.Show(this, ex.Message, "RPI-SSH-MCP",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                finally
                {
                    if (onDone != null) OnUi(onDone);
                }
            });
        }

        // ---------- tiny control factories (shared by tab partials) ----------

        private static Label Lbl(string text, int x, int y, int w = 110)
        {
            return new Label { Text = text, Left = x, Top = y + 3, Width = w, AutoSize = false };
        }

        private static TextBox Txt(int x, int y, int w, string text = "")
        {
            return new TextBox { Left = x, Top = y, Width = w, Text = text };
        }

        private static Button Btn(string text, int x, int y, int w, EventHandler onClick)
        {
            var b = new Button { Text = text, Left = x, Top = y, Width = w, Height = 26 };
            if (onClick != null) b.Click += onClick;
            return b;
        }
    }
}
