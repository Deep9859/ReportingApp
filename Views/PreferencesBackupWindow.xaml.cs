using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp
{
    public partial class PreferencesBackupWindow : Window
    {
        public PreferencesBackupWindow()
        {
            InitializeComponent();
            ContentRendered += (s, e) => ThemeManager.ApplyWindowTheme(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadPreferences();
            LoadBackupSettings();
            LoadBackupHistory();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        // ═══════════════════════════════════════════════════
        //  TAB 1: PREFERENCES
        // ═══════════════════════════════════════════════════
        private void LoadPreferences()
        {
            txtRefreshInterval.Text = Settings.Default.RefreshIntervalSeconds.ToString();
            txtRetentionDays.Text = Settings.Default.DataRetentionDays.ToString();
        }

        private void BtnSavePrefs_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(txtRefreshInterval.Text, out int refresh) || refresh < 10)
            { MessageBox.Show("Refresh interval must be at least 10 seconds.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!int.TryParse(txtRetentionDays.Text, out int retention) || retention < 1)
            { MessageBox.Show("Retention days must be at least 1.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            Settings.Default.RefreshIntervalSeconds = refresh;
            Settings.Default.DataRetentionDays = retention;
            Settings.Default.Save();
            AppLogger.Info("Preferences", $"Refresh: {refresh}s, Retention: {retention} days");
            MessageBox.Show("Preferences saved! Restart app for changes to take effect.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("This will reset ALL settings including SQL, Email, and Shift settings.\n\nThe app will close after reset. Are you sure?",
                "Reset Settings", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                Settings.Default.Reset();
                Settings.Default.IsFirstRun = true;
                Settings.Default.Save();
                AppLogger.Warning("Preferences", "All settings reset to default");
                MessageBox.Show("Settings reset! The app will now close.\nPlease restart.", "Reset Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                Application.Current.Shutdown();
            }
        }

        // ═══════════════════════════════════════════════════
        //  TAB 2: BACKUP
        // ═══════════════════════════════════════════════════
        private void LoadBackupSettings()
        {
            var config = BackupService.GetConfig();
            chkAutoBackup.IsChecked = config.AutoBackupEnabled;
            txtBackupFolder.Text = config.BackupFolderPath;
            txtBackupTime.Text = config.BackupTime;
            txtRetentionDays2.Text = config.RetentionDays.ToString();
            chkAutoArchive.IsChecked = config.ArchiveOldData;
            txtArchiveDays.Text = config.ArchiveAfterDays.ToString();
        }

        private void BtnBrowseBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select any file in the backup folder",
                Filter = "All Files (*.*)|*.*"
            };
            if (dialog.ShowDialog() == true)
            {
                string folder = Path.GetDirectoryName(dialog.FileName) ?? "";
                if (!string.IsNullOrWhiteSpace(folder))
                    txtBackupFolder.Text = folder;
            }
        }

        private void SaveBackupConfig()
        {
            _ = int.TryParse(txtRetentionDays2.Text, out int retention);
            _ = int.TryParse(txtArchiveDays.Text, out int archiveDays);
            if (retention < 1) retention = 30;
            if (archiveDays < 1) archiveDays = 90;
            var config = new BackupService.BackupConfig
            {
                AutoBackupEnabled = chkAutoBackup.IsChecked ?? false,
                BackupFolderPath = txtBackupFolder.Text?.Trim() ?? "",
                BackupTime = txtBackupTime.Text?.Trim() ?? "02:00",
                RetentionDays = retention,
                ArchiveOldData = chkAutoArchive.IsChecked ?? false,
                ArchiveAfterDays = archiveDays
            };
            BackupService.Configure(config);
        }

        private async void BtnBackupNow_Click(object sender, RoutedEventArgs e)
        {
            SaveBackupConfig();
            lblBackupStatus.Text = "Creating backup...";
            var (success, message, _) = await BackupService.CreateBackupAsync();
            lblBackupStatus.Text = message;
            if (success) LoadBackupHistory();
        }

        private async void BtnCsvBackup_Click(object sender, RoutedEventArgs e)
        {
            string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(tableName)) { lblBackupStatus.Text = "Table not configured"; return; }
            SaveBackupConfig();
            lblBackupStatus.Text = "Creating CSV backup...";
            var (success, message, _) = await BackupService.CreateCsvBackupAsync(tableName);
            lblBackupStatus.Text = message;
            if (success) LoadBackupHistory();
        }

        private async void BtnArchiveNow_Click(object sender, RoutedEventArgs e)
        {
            string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(tableName)) { lblBackupStatus.Text = "Table not configured"; return; }
            SaveBackupConfig();
            lblBackupStatus.Text = "Archiving...";
            var (success, message, rows) = await BackupService.ArchiveOldDataAsync(tableName);
            lblBackupStatus.Text = message;
            if (success) LoadBackupHistory();
        }

        // ═══════════════════════════════════════════════════
        //  TAB 3: BACKUP HISTORY
        // ═══════════════════════════════════════════════════
        private void LoadBackupHistory()
        {
            try
            {
                string folder = txtBackupFolder.Text?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                {
                    dgBackups.ItemsSource = null;
                    lblHistoryStatus.Text = "Backup folder not found";
                    return;
                }

                var files = new DirectoryInfo(folder)
                    .GetFiles("*.*", SearchOption.AllDirectories)
                    .OrderByDescending(f => f.CreationTime)
                    .Select(f => new BackupFileInfo
                    {
                        Name = f.Name,
                        Size = FormatSize(f.Length),
                        Created = f.CreationTime,
                        Extension = f.Extension.ToUpper().TrimStart('.'),
                        FullPath = f.FullName
                    })
                    .ToList();

                dgBackups.ItemsSource = files;
                lblHistoryStatus.Text = $"{files.Count} files found";
            }
            catch (Exception ex)
            {
                lblHistoryStatus.Text = $"Error: {ex.Message}";
            }
        }

        private void BtnRefreshBackups_Click(object sender, RoutedEventArgs e)
        {
            LoadBackupHistory();
        }

        private void BtnOpenBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = txtBackupFolder.Text?.Trim() ?? "";
            if (Directory.Exists(folder))
                System.Diagnostics.Process.Start("explorer.exe", folder);
            else
                lblHistoryStatus.Text = "Folder not found";
        }

        private void BtnDeleteBackup_Click(object sender, RoutedEventArgs e)
        {
            if (dgBackups.SelectedItem is not BackupFileInfo selected)
            {
                lblHistoryStatus.Text = "Select a file first";
                return;
            }

            if (MessageBox.Show($"Delete '{selected.Name}'?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    File.Delete(selected.FullPath);
                    LoadBackupHistory();
                    lblHistoryStatus.Text = "File deleted";
                }
                catch (Exception ex)
                {
                    lblHistoryStatus.Text = $"Error: {ex.Message}";
                }
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
            return $"{bytes / (1024.0 * 1024 * 1024):F1} GB";
        }

        private class BackupFileInfo
        {
            public string Name { get; set; } = "";
            public string Size { get; set; } = "";
            public DateTime Created { get; set; }
            public string Extension { get; set; } = "";
            public string FullPath { get; set; } = "";
        }
    }
}
