using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace ReportingApp
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            try { lblAppVersion.Text = "Version: " + Properties.Settings.Default.AppVersion; } catch { }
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

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnVisitWeb_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://www.sprayengineering.com") { UseShellExecute = true }); }
            catch { MessageBox.Show("Could not open browser.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void BtnSendEmail_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("mailto:info@sprayengineering.com") { UseShellExecute = true }); }
            catch { MessageBox.Show("Could not open email client.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void LnkEmail_Click(object sender, MouseButtonEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("mailto:info@sprayengineering.com") { UseShellExecute = true }); }
            catch { }
        }

        private void LnkWeb_Click(object sender, MouseButtonEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://www.sprayengineering.com") { UseShellExecute = true }); }
            catch { }
        }
    }
}
