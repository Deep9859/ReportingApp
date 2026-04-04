using System;
using System.Threading.Tasks;
using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
            {
                AppLogger.Error("App", "Fatal: " + ex.ExceptionObject.ToString());
                MessageBox.Show(
                    "Fatal Error:\n\n" + ex.ExceptionObject.ToString(),
                    "Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            };

            DispatcherUnhandledException += (s, ex) =>
            {
                AppLogger.Error("App", "Error: " + ex.Exception.Message);
                MessageBox.Show(
                    "Error:\n\n" + ex.Exception.Message,
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            TaskScheduler.UnobservedTaskException += (s, ex) =>
            {
                AppLogger.Error("App", "Unobserved task error: " + ex.Exception.InnerException?.Message);
                ex.SetObserved();
            };

            base.OnStartup(e);

            AppLogger.Info("App", "Application starting...");

            bool isFirstRun = Settings.Default.IsFirstRun;

            if (isFirstRun)
            {
                // ─── First-Time Setup ─────────────────────
                AppLogger.Info("App", "First-time setup initiated");

                ShutdownMode = ShutdownMode.OnExplicitShutdown;

                // Step 1: Set password
                var setupPwd = new FirstTimePasswordWindow();
                bool? pwdResult = setupPwd.ShowDialog();
                if (pwdResult != true)
                {
                    Shutdown();
                    return;
                }

                // Step 2: Configure SQL
                var sqlWin = new SqlSettingsWindow();
                sqlWin.ShowDialog();

                // Check if SQL was configured
                string server = Settings.Default.SqlServerName ?? "";
                if (string.IsNullOrWhiteSpace(server))
                {
                    MessageBox.Show(
                        "SQL Settings are required to run the application.\n" +
                        "Please configure SQL settings.",
                        "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                    Shutdown();
                    return;
                }

                // Mark first run complete
                Settings.Default.IsFirstRun = false;
                Settings.Default.Save();

                AppLogger.Success("App", "First-time setup completed");

                ShutdownMode = ShutdownMode.OnMainWindowClose;
                var main = new MainWindow();
                MainWindow = main;
                main.Show();
            }
            else
            {
                // ─── Normal Startup — Direct to Dashboard ─
                AppLogger.Info("App", "Normal startup — loading dashboard");

                // Restore theme preference
                if (Settings.Default.IsDarkTheme)
                    ThemeManager.SetDark(true);

                ShutdownMode = ShutdownMode.OnMainWindowClose;
                var main = new MainWindow();
                MainWindow = main;
                main.Show();
            }
        }
    }
}
