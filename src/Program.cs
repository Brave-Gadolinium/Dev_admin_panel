using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Pult
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dataDir = ResolveDataDir(args);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\Pult.Panel.SingleInstance.v1", out createdNew))
            {
                if (!createdNew)
                {
                    ActivateExistingWindow();
                    return;
                }
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    HandleCrash(dataDir, e.Exception);
                };
                try
                {
                    Application.Run(new MainForm(dataDir));
                }
                catch (Exception ex)
                {
                    HandleCrash(dataDir, ex);
                }
                finally
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
        }

        private static string ResolveDataDir(string[] args)
        {
            string value = null;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i] ?? "";
                    if (arg == "--data-dir" && i + 1 < args.Length)
                    {
                        value = args[i + 1];
                        break;
                    }
                    if (arg.StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase))
                    {
                        value = arg.Substring("--data-dir=".Length);
                        break;
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(value))
            {
                value = Environment.GetEnvironmentVariable("PULT_DATA_DIR");
            }
            if (string.IsNullOrWhiteSpace(value))
            {
                value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pult");
            }
            try
            {
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')));
            }
            catch
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pult");
            }
        }

        private static void ActivateExistingWindow()
        {
            try
            {
                int currentId = Process.GetCurrentProcess().Id;
                foreach (Process process in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
                {
                    if (process.Id == currentId)
                    {
                        continue;
                    }
                    process.Refresh();
                    IntPtr handle = process.MainWindowHandle;
                    if (handle != IntPtr.Zero)
                    {
                        NativeUi.ActivateWindow(handle);
                        break;
                    }
                }
            }
            catch
            {
            }
        }

        private static void HandleCrash(string dataDir, Exception exception)
        {
            string message = exception == null ? "Неизвестная ошибка." : exception.ToString();
            try
            {
                string logs = Path.Combine(dataDir, "logs");
                Directory.CreateDirectory(logs);
                File.AppendAllText(Path.Combine(logs, "panel-crash.log"),
                    "=== " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ===\r\n" + message + "\r\n\r\n",
                    new UTF8Encoding(false));
            }
            catch
            {
            }
            MessageBox.Show("В работе панели произошла ошибка:\r\n\r\n" +
                (exception == null ? message : exception.Message) +
                "\r\n\r\nПодробности записаны в logs\\panel-crash.log.\r\nЗапущенные программы не останавливаются.",
                "Пульт", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
