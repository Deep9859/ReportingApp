using System;
using System.Linq;
using System.Windows;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class LogViewerWindow : Window
    {
        public LogViewerWindow()
        {
            InitializeComponent();
            SetWindowIcon();
            Loaded += (s, e) => LoadLogs();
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

        private void LoadLogs()
        {
            dgLogs.ItemsSource = AppLogger.GetLogs()
                .OrderByDescending(l => l.Timestamp).ToList();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadLogs();

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Clear all logs?", "Confirm",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                AppLogger.Clear();
                LoadLogs();
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
