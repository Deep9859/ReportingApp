using System;
using System.Windows;
using System.Windows.Input;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class PasswordWindow : Window
    {
        private const int MaxAttempts = 5;
        private const int LockoutMinutes = 5;

        public PasswordWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            Loaded += (s, e) => { pwdBox.Clear(); pwdBox.Focus(); CheckLockout(); };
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
            catch (Exception ex)
            {
                AppLogger.Warning("Password", $"Failed to load window icon: {ex.Message}");
            }
        }

        private void CheckLockout()
        {
            string lockoutStr = Settings.Default.LockoutUntil ?? "";
            if (!string.IsNullOrWhiteSpace(lockoutStr) &&
                DateTime.TryParse(lockoutStr, out DateTime lockoutTime))
            {
                if (DateTime.Now < lockoutTime)
                {
                    int remaining = (int)(lockoutTime - DateTime.Now).TotalSeconds;
                    lblError.Text = $"Account locked. Try again in {remaining} seconds.";
                    pwdBox.IsEnabled = false;
                    return;
                }
                else
                {
                    // Lockout expired
                    Settings.Default.LoginAttempts = 0;
                    Settings.Default.LockoutUntil = "";
                    Settings.Default.Save();
                }
            }

            int attempts = Settings.Default.LoginAttempts;
            if (attempts > 0)
                lblAttempts.Text = $"Attempts: {attempts}/{MaxAttempts}";
        }

        private void PwdBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                Ok_Click(sender, e);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            lblError.Text = "";

            // Check lockout
            string lockoutStr = Settings.Default.LockoutUntil ?? "";
            if (!string.IsNullOrWhiteSpace(lockoutStr) &&
                DateTime.TryParse(lockoutStr, out DateTime lockoutTime) &&
                DateTime.Now < lockoutTime)
            {
                int remaining = (int)(lockoutTime - DateTime.Now).TotalSeconds;
                lblError.Text = $"Account locked. Try again in {remaining} seconds.";
                return;
            }

            string entered = pwdBox.Password ?? "";
            string storedHash = Settings.Default.AppPasswordHash ?? "";

            // Backward compatibility: if hash is empty, check old plain text
            bool isValid;
            if (string.IsNullOrWhiteSpace(storedHash))
            {
                // Legacy: no hash stored, use default
                isValid = entered == "admin123";
                if (isValid)
                {
                    // Migrate to hashed password
                    Settings.Default.AppPasswordHash =
                        SecurityHelper.HashPassword("admin123");
                    Settings.Default.Save();
                }
            }
            else
            {
                isValid = SecurityHelper.VerifyPassword(entered, storedHash);
            }

            if (isValid)
            {
                Settings.Default.LoginAttempts = 0;
                Settings.Default.LockoutUntil = "";
                Settings.Default.Save();

                AppLogger.Success("Auth", "Login successful");
                DialogResult = true;
                Close();
                return;
            }

            // Failed attempt
            int attempts = Settings.Default.LoginAttempts + 1;
            Settings.Default.LoginAttempts = attempts;

            if (attempts >= MaxAttempts)
            {
                Settings.Default.LockoutUntil =
                    DateTime.Now.AddMinutes(LockoutMinutes).ToString("o");
                Settings.Default.Save();

                lblError.Text = $"Too many attempts! Locked for {LockoutMinutes} minutes.";
                pwdBox.IsEnabled = false;
                AppLogger.Warning("Auth", "Account locked due to too many attempts");
            }
            else
            {
                Settings.Default.Save();
                lblError.Text = "Incorrect password!";
                lblAttempts.Text = $"Attempts: {attempts}/{MaxAttempts}";
                AppLogger.Warning("Auth", $"Failed login attempt {attempts}/{MaxAttempts}");
            }

            pwdBox.SelectAll();
            pwdBox.Focus();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
