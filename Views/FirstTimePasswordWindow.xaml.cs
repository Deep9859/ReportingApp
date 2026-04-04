using System;
using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class FirstTimePasswordWindow : Window
    {
        public FirstTimePasswordWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            Loaded += (s, e) => txtNewPassword.Focus();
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
            catch { }
        }

        private void BtnSetPassword_Click(object sender, RoutedEventArgs e)
        {
            lblError.Text = "";

            string newPwd = txtNewPassword.Password ?? "";
            string confirmPwd = txtConfirmPassword.Password ?? "";

            if (string.IsNullOrWhiteSpace(newPwd))
            {
                lblError.Text = "Password cannot be empty!";
                txtNewPassword.Focus();
                return;
            }

            if (newPwd.Length < 6)
            {
                lblError.Text = "Password must be at least 6 characters!";
                txtNewPassword.Focus();
                return;
            }

            if (newPwd != confirmPwd)
            {
                lblError.Text = "Passwords do not match!";
                txtConfirmPassword.SelectAll();
                txtConfirmPassword.Focus();
                return;
            }

            // Hash and save
            Settings.Default.AppPasswordHash = SecurityHelper.HashPassword(newPwd);
            Settings.Default.LoginAttempts = 0;
            Settings.Default.Save();

            AppLogger.Success("Setup", "Initial password configured");

            DialogResult = true;
            Close();
        }
    }
}
