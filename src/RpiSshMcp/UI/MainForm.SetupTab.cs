using System;
using System.Collections.Generic;
using System.Windows.Forms;
using RpiSshMcp.Core;

namespace RpiSshMcp.UI
{
    public partial class MainForm
    {
        private CheckedListBox _clbTasks;
        private TextBox _txtSetupLog;
        private Button _btnRunSetup;
        private List<SetupTask> _setupTasks;

        private TabPage BuildSetupTab()
        {
            var page = new TabPage("Pi Setup Wizard") { Padding = new Padding(8) };

            var lbl = new Label
            {
                Left = 10, Top = 10, Width = 940, Height = 30,
                Text = "Provision the Pi over SSH. Tick the tasks to run (all are idempotent; assumes Raspberry Pi OS " +
                       "with passwordless sudo). Connect on the Connection tab first."
            };

            _setupTasks = PiSetup.Tasks();
            _clbTasks = new CheckedListBox
            {
                Left = 10, Top = 45, Width = 340, Height = 380,
                CheckOnClick = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };
            for (int i = 0; i < _setupTasks.Count; i++)
                _clbTasks.Items.Add(_setupTasks[i].Title, _setupTasks[i].DefaultChecked);
            _clbTasks.SelectedIndexChanged += delegate
            {
                int i = _clbTasks.SelectedIndex;
                if (i >= 0) SetStatus(_setupTasks[i].Description);
            };

            _btnRunSetup = Btn("Run Selected Tasks", 10, 435, 150, OnRunSetup);
            _btnRunSetup.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            var btnAll = Btn("All", 170, 435, 50, delegate
            {
                for (int i = 0; i < _clbTasks.Items.Count; i++) _clbTasks.SetItemChecked(i, true);
            });
            btnAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            var btnNone = Btn("None", 225, 435, 50, delegate
            {
                for (int i = 0; i < _clbTasks.Items.Count; i++) _clbTasks.SetItemChecked(i, false);
            });
            btnNone.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            _txtSetupLog = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Left = 360, Top = 45, Width = 580, Height = 420, Font = Mono,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };

            page.Controls.Add(lbl);
            page.Controls.Add(_clbTasks);
            page.Controls.Add(_btnRunSetup);
            page.Controls.Add(btnAll);
            page.Controls.Add(btnNone);
            page.Controls.Add(_txtSetupLog);
            return page;
        }

        private void AppendSetupLog(string text)
        {
            OnUi(delegate
            {
                _txtSetupLog.AppendText(text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
            });
        }

        private void OnRunSetup(object sender, EventArgs e)
        {
            if (!_ssh.IsConnected)
            {
                MessageBox.Show(this, "Connect to the Pi first (Connection tab > Test Connection).",
                    "RPI-SSH-MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var selected = new List<SetupTask>();
            for (int i = 0; i < _clbTasks.Items.Count; i++)
                if (_clbTasks.GetItemChecked(i)) selected.Add(_setupTasks[i]);

            if (selected.Count == 0) return;

            _btnRunSetup.Enabled = false;
            _txtSetupLog.Clear();

            RunAsync("Running setup tasks ...", delegate
            {
                int ok = 0, fail = 0;
                foreach (SetupTask task in selected)
                {
                    AppendSetupLog("\n===== " + task.Title + " =====\n");
                    Logger.Info("Setup task: " + task.Key);
                    SetStatus("Setup: " + task.Title + " ...");
                    try
                    {
                        CommandResult r = _ssh.RunCommand(
                            PiSetup.WrapSudo(task.Script), task.TimeoutSeconds, AppendSetupLog);
                        if (r.Success)
                        {
                            ok++;
                            AppendSetupLog("\n[OK] " + task.Title + "\n");
                        }
                        else
                        {
                            fail++;
                            AppendSetupLog("\n[FAILED exit=" + r.ExitCode +
                                (r.TimedOut ? " TIMEOUT" : "") + "] " + task.Title + "\n" +
                                (string.IsNullOrEmpty(r.StdErr) ? "" : r.StdErr + "\n"));
                        }
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        AppendSetupLog("\n[ERROR] " + task.Title + ": " + ex.Message + "\n");
                        Logger.Error("Setup task " + task.Key, ex);
                    }
                }
                AppendSetupLog("\n===== Setup complete: " + ok + " ok, " + fail + " failed =====\n");
                SetStatus("Setup complete: " + ok + " ok, " + fail + " failed.");
            },
            delegate { _btnRunSetup.Enabled = true; });
        }
    }
}
