using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LocalFanControl
{
    internal static class Program
    {
        private static Mutex _instanceMutex;

        [STAThread]
        private static int Main(string[] args)
        {
            bool mcpStdio = false;
            int? mcpPort = null;
            for (int i = 0; i < args.Length; i++)
            {
                string argument = args[i];
                if (argument.Equals("--mcp", StringComparison.OrdinalIgnoreCase))
                    mcpStdio = true;
                else if (argument.Equals("--port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int parsed;
                    if (int.TryParse(args[i + 1], out parsed) && parsed >= 1024 && parsed <= 65535)
                        mcpPort = parsed;
                    i++;
                }
            }

            if (mcpStdio)
            {
                int port = mcpPort ?? ReadConfiguredPort();
                McpStdioBridge.Run(port);
                return 0;
            }

            bool startHidden = false;
            foreach (string argument in args)
            {
                if (argument.Equals("--autostart", StringComparison.OrdinalIgnoreCase))
                    startHidden = true;
            }

            _instanceMutex = new Mutex(false, "LocalFanControl.SingleInstance");
            if (!_instanceMutex.WaitOne(0, false))
                return 0;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var form = new MainForm(startHidden))
                    Application.Run(form);
            }
            finally
            {
                _instanceMutex.ReleaseMutex();
                _instanceMutex.Dispose();
            }
            return 0;
        }

        private static int ReadConfiguredPort()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.xml");
                AppConfig config = AppConfig.Load(configPath);
                return config.McpPort;
            }
            catch
            {
                return 18765;
            }
        }
    }
}
