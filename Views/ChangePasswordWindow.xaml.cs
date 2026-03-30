using System;
using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class ChangePasswordWindow : Window
    {
        public ChangePasswordWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            Loaded += (s, e) => { txtOldPassword.Clear(); txtNewPassword.Clear(); txtConfirmPassword.Clear(); txtOldPassword.Focus(); };
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void SetWindowIcon()
        {
            try
            {
                string iconPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.ico");
                if (System.IO.File.Exists(iconPath))
                    Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(iconPath));
            }
            catch { }
        }

        private void BtnChange_Click(object sender, RoutedEventArgs e)
        {
            lblError.Text = "";
            string oldPwd = txtOldPassword.Password ?? "";
            string newPwd = txtNewPassword.Password ?? "";
            string confirmPwd = txtConfirmPassword.Password ?? "";

            string storedHash = Settings.Default.AppPasswordHash ?? "";
            bool isValid = string.IsNullOrWhiteSpace(storedHash)
                ? oldPwd == "admin123"
                : SecurityHelper.VerifyPassword(oldPwd, storedHash);

            if (!isValid) { lblError.Text = "Current password is incorrect!"; txtOldPassword.Focus(); return; }
            if (string.IsNullOrWhiteSpace(newPwd)) { lblError.Text = "New password cannot be empty!"; txtNewPassword.Focus(); return; }
            if (newPwd.Length < 6) { lblError.Text = "Password must be at least 6 characters!"; txtNewPassword.Focus(); return; }
            if (newPwd != confirmPwd) { lblError.Text = "Passwords do not match!"; txtConfirmPassword.Focus(); return; }

            Settings.Default.AppPasswordHash = SecurityHelper.HashPassword(newPwd);
            Settings.Default.Save();

            AppLogger.Success("Auth", "Password changed successfully");
            MessageBox.Show("Password changed successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
    }
}
