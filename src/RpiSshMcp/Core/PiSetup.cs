using System;
using System.Collections.Generic;

namespace RpiSshMcp.Core
{
    public class SetupTask
    {
        public string Key;
        public string Title;
        public string Description;
        public string Script;          // runs on the Pi via: sudo bash -c '<script>'
        public bool DefaultChecked;
        public int TimeoutSeconds = 600;
    }

    /// <summary>
    /// The Pi provisioning recipes used by the Setup Wizard tab. Everything is
    /// idempotent and assumes Raspberry Pi OS with passwordless sudo (the default).
    /// </summary>
    public static class PiSetup
    {
        public static List<SetupTask> Tasks()
        {
            return new List<SetupTask>
            {
                new SetupTask
                {
                    Key = "update", Title = "Update package lists + upgrade",
                    Description = "apt-get update && apt-get upgrade (can take a while)",
                    DefaultChecked = true, TimeoutSeconds = 1800,
                    Script = "export DEBIAN_FRONTEND=noninteractive; apt-get update -y && apt-get upgrade -y"
                },
                new SetupTask
                {
                    Key = "essentials", Title = "Install essentials (git, pip, i2c-tools, avahi)",
                    Description = "Common tooling for piloting and provisioning",
                    DefaultChecked = true, TimeoutSeconds = 900,
                    Script = "export DEBIAN_FRONTEND=noninteractive; apt-get install -y git python3-pip python3-venv i2c-tools avahi-daemon"
                },
                new SetupTask
                {
                    Key = "gpio", Title = "Install GPIO tooling (raspi-gpio, gpiozero, pigpio)",
                    Description = "Enables the MCP 'gpio' tool and pigpiod daemon",
                    DefaultChecked = true, TimeoutSeconds = 900,
                    Script = "export DEBIAN_FRONTEND=noninteractive; apt-get install -y raspi-gpio python3-gpiozero pigpio python3-pigpio; systemctl enable pigpiod 2>/dev/null; systemctl start pigpiod 2>/dev/null; true"
                },
                new SetupTask
                {
                    Key = "camera_stack", Title = "Install camera stack (libcamera apps)",
                    Description = "Enables the MCP 'capture_photo' tool",
                    DefaultChecked = false, TimeoutSeconds = 900,
                    Script = "export DEBIAN_FRONTEND=noninteractive; apt-get install -y libcamera-apps 2>/dev/null || apt-get install -y rpicam-apps"
                },
                new SetupTask
                {
                    Key = "i2c", Title = "Enable I2C bus",
                    Description = "raspi-config nonint do_i2c 0",
                    DefaultChecked = true, TimeoutSeconds = 60,
                    Script = "raspi-config nonint do_i2c 0"
                },
                new SetupTask
                {
                    Key = "spi", Title = "Enable SPI bus",
                    Description = "raspi-config nonint do_spi 0",
                    DefaultChecked = true, TimeoutSeconds = 60,
                    Script = "raspi-config nonint do_spi 0"
                },
                new SetupTask
                {
                    Key = "onewire", Title = "Enable 1-Wire bus",
                    Description = "raspi-config nonint do_onewire 0 (DS18B20 sensors etc.)",
                    DefaultChecked = false, TimeoutSeconds = 60,
                    Script = "raspi-config nonint do_onewire 0"
                },
                new SetupTask
                {
                    Key = "ssh_persist", Title = "Ensure SSH enabled at boot",
                    Description = "systemctl enable ssh",
                    DefaultChecked = true, TimeoutSeconds = 60,
                    Script = "systemctl enable ssh && systemctl start ssh"
                },
                new SetupTask
                {
                    Key = "workspace", Title = "Create ~/mcp-workspace on the Pi",
                    Description = "A scratch directory the MCP tools use for transfers/photos",
                    DefaultChecked = true, TimeoutSeconds = 60,
                    Script = "install -d -o \"$SUDO_USER\" -g \"$SUDO_USER\" \"/home/$SUDO_USER/mcp-workspace\""
                },
                new SetupTask
                {
                    Key = "docker", Title = "Install Docker (optional)",
                    Description = "get.docker.com convenience script + adds user to docker group",
                    DefaultChecked = false, TimeoutSeconds = 1800,
                    Script = "command -v docker >/dev/null 2>&1 || (curl -fsSL https://get.docker.com | sh); usermod -aG docker \"$SUDO_USER\" 2>/dev/null; true"
                },
            };
        }

        /// <summary>Wrap a recipe script for execution under sudo bash.</summary>
        public static string WrapSudo(string script)
        {
            // single-quote-safe embedding: ' -> '\''
            return "sudo bash -c '" + script.Replace("'", "'\\''") + "'";
        }
    }
}
