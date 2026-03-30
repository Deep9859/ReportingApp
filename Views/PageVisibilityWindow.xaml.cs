using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class PageVisibilityWindow : Window
    {
        public PageVisibilityWindow()
        {
            InitializeComponent();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            string vis = Settings.Default.PageVisibility ?? "";
            tglLiveData.IsChecked = IsVis(vis, "LiveData", true);
            tglTrends.IsChecked = IsVis(vis, "Trends", true);
            tglCustomData.IsChecked = IsVis(vis, "CustomData", true);
            tglShiftReport.IsChecked = IsVis(vis, "ShiftReport", true);
            tglCharts.IsChecked = IsVis(vis, "Charts", true);
            tglEmail.IsChecked = IsVis(vis, "Email", true);
            tglAutoReport.IsChecked = IsVis(vis, "AutoReport", true);
        }

        private static bool IsVis(string setting, string key, bool def)
        {
            if (string.IsNullOrWhiteSpace(setting)) return def;
            foreach (var pair in setting.Split(';'))
            {
                var parts = pair.Split('=');
                if (parts.Length == 2 && parts[0].Trim() == key)
                    return bool.TryParse(parts[1].Trim(), out bool val) ? val : def;
            }
            return def;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string vis = $"LiveData={tglLiveData.IsChecked};Trends={tglTrends.IsChecked};" +
                         $"CustomData={tglCustomData.IsChecked};ShiftReport={tglShiftReport.IsChecked};" +
                         $"Charts={tglCharts.IsChecked};Email={tglEmail.IsChecked};" +
                         $"AutoReport={tglAutoReport.IsChecked}";
            Settings.Default.PageVisibility = vis;
            Settings.Default.Save();

            AppLogger.Info("Settings", "Page visibility updated");
            MessageBox.Show("Page visibility saved! Changes will apply now.",
                "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
