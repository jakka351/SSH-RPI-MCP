using System;
using System.Windows.Forms;

namespace RpiSshMcp
{
    internal static class Program
    {
        /// <summary>
        /// Entry point. Two personalities:
        ///   RpiSshMcp.exe                          -> WinForms Mission Control GUI
        ///   RpiSshMcp.exe --mcp [--profile name]   -> headless MCP server over stdio
        /// </summary>
        [STAThread]
        private static int Main(string[] args)
        {
            bool mcpMode = false;
            string profileName = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--mcp", StringComparison.OrdinalIgnoreCase))
                    mcpMode = true;
                else if (string.Equals(a, "--profile", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    profileName = args[++i];
            }

            if (mcpMode)
            {
                try
                {
                    return Mcp.McpServer.Run(profileName);
                }
                catch (Exception ex)
                {
                    // stdout is reserved for MCP JSON-RPC; diagnostics go to stderr.
                    Console.Error.WriteLine("[rpi-ssh-mcp] fatal: " + ex);
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new UI.MainForm());
            return 0;
        }
    }
}
