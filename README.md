# RPI-SSH-MCP — Raspberry Pi Mission Control

Pilot a Raspberry Pi from Claude (or any MCP client) over SSH — from Windows.

One .NET Framework 4.8.1 WinForms EXE with two personalities:

| Mode | Command | What it does |
|------|---------|--------------|
| **Mission Control GUI** | `RpiSshMcp.exe` | Configure the Pi connection, provision the Pi, quick terminal, register the MCP server |
| **MCP server** | `RpiSshMcp.exe --mcp [--profile name]` | Headless MCP server over stdio; your MCP client spawns this |

```
┌─────────────┐   stdio (JSON-RPC / MCP)   ┌──────────────────┐    SSH / SFTP    ┌──────────────┐
│ Claude Code │ ─────────────────────────► │ RpiSshMcp.exe    │ ───────────────► │ Raspberry Pi │
│ / Desktop   │                            │   --mcp (Win)    │                  │  (any model) │
└─────────────┘                            └──────────────────┘                  └──────────────┘
```

## Build

Requires the .NET SDK (any recent version) plus the .NET Framework 4.8.1 targeting pack
(installed with Visual Studio 2022).

```bash
dotnet build RpiSshMcp.sln -c Release
```

Output: `src\RpiSshMcp\bin\Release\net481\RpiSshMcp.exe`

## Quick start

1. **Launch the GUI** and fill in the **Connection** tab: host (`raspberrypi.local` or IP),
   username, password *or* private key. Click **Test Connection** — you should see the Pi
   model, OS, temperature and disk summary. Click **Save Profile**.
2. *(Optional)* Run the **Pi Setup Wizard** tab to provision the Pi over SSH:
   apt update/upgrade, GPIO tooling (`raspi-gpio`, pigpio), camera stack, enable I2C/SPI/1-Wire,
   avahi, an `~/mcp-workspace` directory, optionally Docker. Live output streams into the log pane.
3. **Register the MCP server** on the **MCP Server** tab — pick one:
   - **Claude Code**: copy the generated `claude mcp add rpi-pilot -- "...RpiSshMcp.exe" --mcp --profile default` and run it in your project.
   - **.mcp.json**: click *Write .mcp.json to folder…* and point it at your project.
   - **Claude Desktop**: one click merges the server into `%APPDATA%\Claude\claude_desktop_config.json` (with backup).
4. Click **Run MCP Self-Test** to verify the handshake, then restart your MCP client and ask Claude to
   *"check the Pi's temperature"* or *"blink the LED on GPIO 17"*.

## MCP tools

| Tool | Purpose |
|------|---------|
| `run_command` | Run any shell command/script, returns exit code + stdout/stderr |
| `system_info` | Model, OS, kernel, uptime, CPU temp, throttling, memory, disk |
| `gpio` | Read/write/set-mode on BCM pins (raspi-gpio, pinctrl fallback for Pi 5) |
| `read_file` / `write_file` | Remote text file I/O via SFTP |
| `push_file` / `pull_file` | Transfer files Windows ⇄ Pi via SFTP |
| `list_dir` | Directory listing |
| `service_control` | systemd status/start/stop/restart/enable/disable |
| `process_list` | Top processes by CPU |
| `network_info` | Interfaces, IPs, Wi-Fi SSID, route, DNS |
| `capture_photo` | Pi camera snapshot, auto-downloaded to Windows |
| `power` | Reboot/shutdown — **off by default**, enable per profile in the GUI |

## Security notes

- Passwords/passphrases are stored **DPAPI-encrypted** (current Windows user scope) in
  `%APPDATA%\RpiSshMcp\profiles.json` — never in plain text, and the MCP config files
  contain no credentials at all (just the EXE path and profile name).
- Host keys are **trust-on-first-use**; the fingerprint is shown on the Connection tab and logged —
  verify it against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the Pi if you care.
- `reboot`/`shutdown` are refused unless *Allow power control* is ticked in the profile.
- The setup wizard assumes Raspberry Pi OS's default passwordless `sudo`.
- Anything `run_command` can do, your MCP client can do — scope your Pi user accordingly.

## Layout

```
RpiSshMcp.sln
src/RpiSshMcp/
  Program.cs               entry point: GUI vs --mcp
  Core/                    profiles (DPAPI), SSH/SFTP engine, setup recipes, logging
  Mcp/                     stdio JSON-RPC server, tool catalog, client registration
  UI/                      MainForm partials: Connection / Setup / Terminal / MCP / Log tabs
```

Logs: `%APPDATA%\RpiSshMcp\rpi-ssh-mcp.log` (mirrored to stderr in `--mcp` mode).
