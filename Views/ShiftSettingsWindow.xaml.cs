using System;
using System.Windows;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class ShiftSettingsWindow : Window
    {
        public ShiftSettingsWindow()
        {
            InitializeComponent();
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SEDL.ico");
                if (System.IO.File.Exists(p)) Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(p));
            }
            catch { }
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < 24; i++) { string t = i.ToString("00") + ":00"; cmbShiftAStart.Items.Add(t); cmbShiftBStart.Items.Add(t); cmbShiftCStart.Items.Add(t); }

            int a = Settings.Default.ShiftAStart, b = Settings.Default.ShiftBStart, c = Settings.Default.ShiftCStart;
            if (a == 0 && b == 0 && c == 0) { a = 6; b = 14; c = 22; }
            cmbShiftAStart.SelectedIndex = a; cmbShiftBStart.SelectedIndex = b; cmbShiftCStart.SelectedIndex = c;

            cmbShiftAStart.SelectionChanged += (s, ev) => UpdateLabels();
            cmbShiftBStart.SelectionChanged += (s, ev) => UpdateLabels();
            cmbShiftCStart.SelectionChanged += (s, ev) => UpdateLabels();
            UpdateLabels();
        }

        private void UpdateLabels()
        {
            int a = cmbShiftAStart.SelectedIndex, b = cmbShiftBStart.SelectedIndex, c = cmbShiftCStart.SelectedIndex;
            lblShiftARange.Text = $"{a:00}:00 > {b:00}:00";
            lblShiftBRange.Text = $"{b:00}:00 > {c:00}:00";
            lblShiftCRange.Text = $"{c:00}:00 > {a:00}:00 (+1)";
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            int a = cmbShiftAStart.SelectedIndex, b = cmbShiftBStart.SelectedIndex, c = cmbShiftCStart.SelectedIndex;
            if (a == b || b == c || a == c) { MessageBox.Show("Shift times cannot be same!", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            Settings.Default.ShiftAStart = a; Settings.Default.ShiftBStart = b; Settings.Default.ShiftCStart = c;
            Settings.Default.Save();

            AppLogger.Success("Shift", $"Shift settings saved: A={a:00}, B={b:00}, C={c:00}");
            MessageBox.Show($"Shift settings saved!\n\nShift A: {a:00}:00-{b:00}:00\nShift B: {b:00}:00-{c:00}:00\nShift C: {c:00}:00-{a:00}:00",
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
