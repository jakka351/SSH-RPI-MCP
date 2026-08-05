using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using RpiSshMcp.Core;

namespace RpiSshMcp.UI
{
    public partial class MainForm
    {
        private ComboBox _cboProfiles;
        private TextBox _txtProfileName, _txtHost, _txtUser, _txtPassword, _txtKeyPath, _txtKeyPass;
        private NumericUpDown _numPort, _numTimeout;
        private RadioButton _rbPassword, _rbKey;
        private CheckBox _chkAllowPower;
        private Button _btnTest, _btnDisconnect;
        private Label _lblConnResult;
        private TextBox _txtPiSummary;

        private TabPage BuildConnectionTab()
        {
            var page = new TabPage("Connection") { Padding = new Padding(8) };

            var grpProfile = new GroupBox { Text = "Profile", Left = 10, Top = 8, Width = 450, Height = 66 };
            _cboProfiles = new ComboBox { Left = 15, Top = 25, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
            _cboProfiles.SelectedIndexChanged += OnProfileSelected;
            grpProfile.Controls.Add(_cboProfiles);
            grpProfile.Controls.Add(Btn("New", 265, 24, 55, OnNewProfile));
            grpProfile.Controls.Add(Btn("Delete", 325, 24, 60, OnDeleteProfile));

            var grpConn = new GroupBox { Text = "Raspberry Pi connection", Left = 10, Top = 82, Width = 450, Height = 320 };
            int y = 28;
            grpConn.Controls.Add(Lbl("Profile name", 15, y));
            _txtProfileName = Txt(130, y, 200, "default");
            grpConn.Controls.Add(_txtProfileName);
            y += 32;

            grpConn.Controls.Add(Lbl("Host / IP", 15, y));
            _txtHost = Txt(130, y, 200, "raspberrypi.local");
            grpConn.Controls.Add(_txtHost);
            grpConn.Controls.Add(Lbl("Port", 340, y, 35));
            _numPort = new NumericUpDown { Left = 378, Top = y, Width = 60, Minimum = 1, Maximum = 65535, Value = 22 };
            grpConn.Controls.Add(_numPort);
            y += 32;

            grpConn.Controls.Add(Lbl("Username", 15, y));
            _txtUser = Txt(130, y, 200, "pi");
            grpConn.Controls.Add(_txtUser);
            y += 36;

            _rbPassword = new RadioButton { Text = "Password auth", Left = 15, Top = y, Width = 120, Checked = true };
            _rbKey = new RadioButton { Text = "Private key auth", Left = 145, Top = y, Width = 130 };
            _rbPassword.CheckedChanged += delegate { UpdateAuthEnable(); };
            grpConn.Controls.Add(_rbPassword);
            grpConn.Controls.Add(_rbKey);
            y += 28;

            grpConn.Controls.Add(Lbl("Password", 15, y));
            _txtPassword = Txt(130, y, 200);
            _txtPassword.UseSystemPasswordChar = true;
            grpConn.Controls.Add(_txtPassword);
            y += 32;

            grpConn.Controls.Add(Lbl("Key file", 15, y));
            _txtKeyPath = Txt(130, y, 240);
            grpConn.Controls.Add(_txtKeyPath);
            grpConn.Controls.Add(Btn("...", 375, y - 1, 34, OnBrowseKey));
            y += 32;

            grpConn.Controls.Add(Lbl("Key passphrase", 15, y));
            _txtKeyPass = Txt(130, y, 200);
            _txtKeyPass.UseSystemPasswordChar = true;
            grpConn.Controls.Add(_txtKeyPass);
            y += 36;

            grpConn.Controls.Add(Lbl("Cmd timeout (s)", 15, y));
            _numTimeout = new NumericUpDown { Left = 130, Top = y, Width = 70, Minimum = 5, Maximum = 3600, Value = 60 };
            grpConn.Controls.Add(_numTimeout);
            _chkAllowPower = new CheckBox
            {
                Text = "Allow power control (reboot/shutdown) via MCP",
                Left = 15, Top = y + 28, Width = 400
            };
            grpConn.Controls.Add(_chkAllowPower);

            var btnSave = Btn("Save Profile", 10, 412, 110, OnSaveProfile);
            _btnTest = Btn("Test Connection", 130, 412, 130, OnTestConnection);
            _btnDisconnect = Btn("Disconnect", 270, 412, 100, OnDisconnect);
            _lblConnResult = new Label
            {
                Left = 10, Top = 448, Width = 450, Height = 40,
                Text = "Not tested yet.", ForeColor = Color.DimGray
            };

            _txtPiSummary = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Left = 480, Top = 16, Width = 460, Height = 470, Font = Mono,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Text = "Pi summary appears here after Test Connection." + Environment.NewLine
            };

            page.Controls.Add(grpProfile);
            page.Controls.Add(grpConn);
            page.Controls.Add(btnSave);
            page.Controls.Add(_btnTest);
            page.Controls.Add(_btnDisconnect);
            page.Controls.Add(_lblConnResult);
            page.Controls.Add(_txtPiSummary);

            UpdateAuthEnable();
            return page;
        }

        private void UpdateAuthEnable()
        {
            bool pw = _rbPassword.Checked;
            _txtPassword.Enabled = pw;
            _txtKeyPath.Enabled = !pw;
            _txtKeyPass.Enabled = !pw;
        }

        // ---------- profile plumbing ----------

        private void LoadProfilesIntoUi()
        {
            List<ConnectionProfile> all = ProfileStore.Load();
            _cboProfiles.Items.Clear();
            foreach (ConnectionProfile p in all) _cboProfiles.Items.Add(p.Name);
            if (_cboProfiles.Items.Count > 0) _cboProfiles.SelectedIndex = 0;
            RefreshMcpTab();
        }

        private void OnProfileSelected(object sender, EventArgs e)
        {
            string name = _cboProfiles.SelectedItem as string;
            if (name == null) return;
            ConnectionProfile p = ProfileStore.Get(name);
            if (p == null) return;

            _txtProfileName.Text = p.Name;
            _txtHost.Text = p.Host;
            _numPort.Value = Math.Max(1, Math.Min(65535, p.Port));
            _txtUser.Text = p.Username;
            bool key = string.Equals(p.AuthMethod, "key", StringComparison.OrdinalIgnoreCase);
            _rbKey.Checked = key;
            _rbPassword.Checked = !key;
            _txtPassword.Text = p.GetPassword() ?? "";
            _txtKeyPath.Text = p.PrivateKeyPath ?? "";
            _txtKeyPass.Text = p.GetKeyPassphrase() ?? "";
            _chkAllowPower.Checked = p.AllowPowerControl;
            _numTimeout.Value = Math.Max(5, Math.Min(3600, p.CommandTimeoutSeconds));
            RefreshMcpTab();
        }

        private ConnectionProfile BuildProfileFromForm()
        {
            var p = new ConnectionProfile
            {
                Name = string.IsNullOrEmpty(_txtProfileName.Text.Trim()) ? "default" : _txtProfileName.Text.Trim(),
                Host = _txtHost.Text.Trim(),
                Port = (int)_numPort.Value,
                Username = _txtUser.Text.Trim(),
                AuthMethod = _rbKey.Checked ? "key" : "password",
                PrivateKeyPath = _txtKeyPath.Text.Trim(),
                AllowPowerControl = _chkAllowPower.Checked,
                CommandTimeoutSeconds = (int)_numTimeout.Value
            };
            p.SetPassword(_txtPassword.Text);
            p.SetKeyPassphrase(_txtKeyPass.Text);
            return p;
        }

        private void OnNewProfile(object sender, EventArgs e)
        {
            _cboProfiles.SelectedIndex = -1;
            _txtProfileName.Text = "pi-" + DateTime.Now.ToString("HHmmss");
            _txtHost.Text = "raspberrypi.local";
            _numPort.Value = 22;
            _txtUser.Text = "pi";
            _rbPassword.Checked = true;
            _txtPassword.Text = "";
            _txtKeyPath.Text = "";
            _txtKeyPass.Text = "";
            _chkAllowPower.Checked = false;
            _numTimeout.Value = 60;
        }

        private void OnSaveProfile(object sender, EventArgs e)
        {
            ConnectionProfile p = BuildProfileFromForm();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show(this, "Host is required.", "RPI-SSH-MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ProfileStore.Upsert(p);
            Logger.Info("Saved profile '" + p.Name + "' (" + p.Username + "@" + p.Host + ":" + p.Port + ")");
            LoadProfilesIntoUi();
            _cboProfiles.SelectedItem = p.Name;
            SetStatus("Profile '" + p.Name + "' saved.");
        }

        private void OnDeleteProfile(object sender, EventArgs e)
        {
            string name = _cboProfiles.SelectedItem as string;
            if (name == null) return;
            if (MessageBox.Show(this, "Delete profile '" + name + "'?", "RPI-SSH-MCP",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            ProfileStore.Delete(name);
            LoadProfilesIntoUi();
        }

        private void OnBrowseKey(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Select private key file",
                Filter = "Key files (*.pem;*.key;id_*)|*.pem;*.key;id_*|All files (*.*)|*.*"
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtKeyPath.Text = dlg.FileName;
                    _rbKey.Checked = true;
                }
            }
        }

        // ---------- connect / test ----------

        private void OnTestConnection(object sender, EventArgs e)
        {
            ConnectionProfile p = BuildProfileFromForm();
            _btnTest.Enabled = false;
            _lblConnResult.Text = "Connecting to " + p.Username + "@" + p.Host + ":" + p.Port + " ...";
            _lblConnResult.ForeColor = Color.DimGray;

            RunAsync("Connecting to " + p.Host + " ...", delegate
            {
                _ssh.Connect(p);
                CommandResult r = _ssh.RunCommand(
                    "echo \"MODEL: $(tr -d '\\0' < /proc/device-tree/model 2>/dev/null)\"; " +
                    "echo \"OS: $(. /etc/os-release 2>/dev/null; echo $PRETTY_NAME)\"; " +
                    "echo \"KERNEL: $(uname -r)\"; echo \"HOSTNAME: $(hostname)\"; " +
                    "echo \"UPTIME: $(uptime -p 2>/dev/null || uptime)\"; " +
                    "echo \"CPU_TEMP: $(vcgencmd measure_temp 2>/dev/null || echo n/a)\"; " +
                    "echo; df -h /; echo; free -h", 30);

                SetConnected(true, p.Username + "@" + p.Host);
                OnUi(delegate
                {
                    _lblConnResult.Text = "Connected OK. Host key: " +
                        (_ssh.LastHostKeyFingerprint ?? "n/a");
                    _lblConnResult.ForeColor = Color.Green;
                    _txtPiSummary.Text = r.StdOut.Replace("\n", Environment.NewLine);
                });
            },
            delegate
            {
                _btnTest.Enabled = true;
                if (!_ssh.IsConnected)
                {
                    _lblConnResult.Text = "Connection failed - see Log tab.";
                    _lblConnResult.ForeColor = Color.Firebrick;
                    SetConnected(false, "");
                }
            });
        }

        private void OnDisconnect(object sender, EventArgs e)
        {
            _ssh.Disconnect();
            SetConnected(false, "");
            SetStatus("Disconnected.");
        }
    }
}
