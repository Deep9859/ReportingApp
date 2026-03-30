using System;
using System.Windows;
using System.Windows.Input;

namespace ReportingApp
{
    public partial class SettingsMenuWindow : Window
    {
        public string SelectedOption { get; private set; } = "";

        public SettingsMenuWindow()
        {
            InitializeComponent();
            SetWindowIcon();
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

        private void Option_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender == borderPwd) rbPassword.IsChecked = true;
            else if (sender == borderSql) rbSql.IsChecked = true;
            else if (sender == borderShift) rbShift.IsChecked = true;
            else if (sender == borderPrefs) rbPreferences.IsChecked = true;
            else if (sender == borderPageVis) rbPageVisibility.IsChecked = true;
            else if (sender == borderValueMode) rbValueMode.IsChecked = true;
            else if (sender == borderLogs) rbLogs.IsChecked = true;
            else if (sender == borderAbout) rbAbout.IsChecked = true;
        }

        private void BtnOpen_Click(object sender, RoutedEventArgs e)
        {
            if (rbPassword.IsChecked == true) SelectedOption = "Password";
            else if (rbSql.IsChecked == true) SelectedOption = "SQL";
            else if (rbShift.IsChecked == true) SelectedOption = "Shift";
            else if (rbPreferences.IsChecked == true) SelectedOption = "Preferences";
            else if (rbPageVisibility.IsChecked == true) SelectedOption = "PageVisibility";
            else if (rbValueMode.IsChecked == true) SelectedOption = "ValueMode";
            else if (rbLogs.IsChecked == true) SelectedOption = "Logs";
            else if (rbAbout.IsChecked == true) SelectedOption = "About";

            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
