using System;
using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class AppPreferencesWindow : Window
    {
        public AppPreferencesWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void SetWindowIcon()
        {
            try
            {
                string iconPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "SEDL.ico");
                if (System.IO.File.Exists(iconPath))
                    Icon = new System.Windows.Media.Imaging
                        .BitmapImage(new Uri(iconPath));
            }
            catch { }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            txtRefreshInterval.Text = Settings.Default.RefreshIntervalSeconds.ToString();
            txtRetentionDays.Text = Settings.Default.DataRetentionDays.ToString();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(txtRefreshInterval.Text, out int refresh) || refresh < 10)
            {
                MessageBox.Show("Refresh interval must be at least 10 seconds.",
                    "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(txtRetentionDays.Text, out int retention) || retention < 1)
            {
                MessageBox.Show("Retention days must be at least 1.",
                    "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Settings.Default.RefreshIntervalSeconds = refresh;
            Settings.Default.DataRetentionDays = retention;
            Settings.Default.Save();

            AppLogger.Info("Preferences", $"Refresh: {refresh}s, Retention: {retention} days");

            MessageBox.Show("Preferences saved! Restart app for changes to take effect.",
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(
                "This will reset ALL settings including SQL, Email, and Shift settings.\n\n" +
                "The app will close after reset. Are you sure?",
                "Reset Settings", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                Settings.Default.Reset();
                Settings.Default.IsFirstRun = true;
                Settings.Default.Save();

                AppLogger.Warning("Preferences", "All settings reset to default");

                MessageBox.Show("Settings reset! The app will now close.\nPlease restart.",
                    "Reset Complete", MessageBoxButton.OK, MessageBoxImage.Information);

                Application.Current.Shutdown();
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
