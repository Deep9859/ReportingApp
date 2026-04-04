using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class SqlSettingsWindow : Window
    {
        public SqlSettingsWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            LoadSettings();
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void SetWindowIcon()
        {
            try
            {
                string iconPath = System.IO.Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "SEDL.png");
                if (System.IO.File.Exists(iconPath))
                    Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(iconPath));
            }
            catch (Exception ex)
            {
                AppLogger.Warning("SqlSettings", $"Failed to load window icon: {ex.Message}");
            }
        }

        private void LoadSettings()
        {
            txtServer.Text = Settings.Default.SqlServerName;
            txtDatabase.Text = Settings.Default.SqlDatabaseName;
            txtTable.Text = Settings.Default.SqlTableName;

            bool sqlAuth = Settings.Default.SqlAuthMode == "SQL";
            rbSqlAuth.IsChecked = sqlAuth;
            rbWinAuth.IsChecked = !sqlAuth;

            if (sqlAuth)
            {
                txtUsername.Text = Settings.Default.SqlUsername;
                txtSqlPassword.Password = SecurityHelper.Decrypt(
                    Settings.Default.SqlPassword ?? "");
            }

            UpdateAuthFields();
        }

        private void RbAuth_Checked(object sender, RoutedEventArgs e) => UpdateAuthFields();

        private void UpdateAuthFields()
        {
            if (rbSqlAuth == null) return;
            bool isSqlAuth = rbSqlAuth.IsChecked == true;
            var vis = isSqlAuth ? Visibility.Visible : Visibility.Collapsed;

            if (lblUsername != null) lblUsername.Visibility = vis;
            if (borderUsername != null) borderUsername.Visibility = vis;
            if (lblSqlPassword != null) lblSqlPassword.Visibility = vis;
            if (borderSqlPassword != null) borderSqlPassword.Visibility = vis;
        }

        private string BuildConnectionString()
        {
            string server = txtServer.Text.Trim();
            string database = txtDatabase.Text.Trim();

            if (rbSqlAuth.IsChecked == true)
                return $"Server={server};Database={database};" +
                       $"User Id={txtUsername.Text.Trim()};" +
                       $"Password={txtSqlPassword.Password};" +
                       $"TrustServerCertificate=True;Connect Timeout=5;Encrypt=True;";

            return $"Server={server};Database={database};" +
                   $"Integrated Security=True;TrustServerCertificate=True;" +
                   $"Connect Timeout=5;Encrypt=True;";
        }

        private void Check_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtServer.Text) || string.IsNullOrEmpty(txtDatabase.Text))
            {
                MessageBox.Show("Please enter Server and Database name!", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using SqlConnection conn = new(BuildConnectionString());
                conn.Open();
                MessageBox.Show($"Connection successful!\n\nServer: {txtServer.Text}\n" +
                    $"Database: {txtDatabase.Text}", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                AppLogger.Success("SQL", "Test connection successful");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Connection failed!\n\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                AppLogger.Error("SQL", "Test connection failed: " + SanitizeLogMessage(ex.Message));
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtServer.Text) ||
                string.IsNullOrEmpty(txtDatabase.Text) ||
                string.IsNullOrEmpty(txtTable.Text))
            {
                MessageBox.Show("Please fill all fields!", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Settings.Default.SqlServerName = txtServer.Text.Trim();
            Settings.Default.SqlDatabaseName = txtDatabase.Text.Trim();
            Settings.Default.SqlTableName = txtTable.Text.Trim();
            Settings.Default.SqlAuthMode = rbSqlAuth.IsChecked == true ? "SQL" : "Windows";

            if (rbSqlAuth.IsChecked == true)
            {
                Settings.Default.SqlUsername = txtUsername.Text.Trim();
                Settings.Default.SqlPassword = SecurityHelper.Encrypt(txtSqlPassword.Password);
            }
            else
            {
                Settings.Default.SqlUsername = "";
                Settings.Default.SqlPassword = "";
            }

            Settings.Default.Save();

            if (Application.Current.MainWindow is MainWindow mw)
                mw.RefreshSqlStatus();

            AppLogger.Success("SQL", "Database settings saved");

            MessageBox.Show("Database settings saved!", "Success",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private static string SanitizeLogMessage(string msg)
        {
            return System.Text.RegularExpressions.Regex.Replace(msg,
                @"(Password|pwd|User Id|uid)\s*=\s*[^;]+",
                "$1=***", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
    }
}
