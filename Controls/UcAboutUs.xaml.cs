using System;
using System.Windows;
using System.Windows.Controls;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcAboutUs : UserControl
    {
        private bool _isThemeSubscribed;

        public UcAboutUs()
        {
            InitializeComponent();
            Unloaded += UserControl_Unloaded;
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyTheme();
            SubscribeTheme();
        }

        private void UserControl_Unloaded(object? sender, RoutedEventArgs e)
        {
            UnsubscribeTheme();
        }

        private void SubscribeTheme()
        {
            if (_isThemeSubscribed) return;
            ThemeManager.ThemeChanged += OnThemeChanged;
            _isThemeSubscribed = true;
        }

        private void UnsubscribeTheme()
        {
            if (!_isThemeSubscribed) return;
            ThemeManager.ThemeChanged -= OnThemeChanged;
            _isThemeSubscribed = false;
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(ApplyTheme);
        }

        private void ApplyTheme()
        {
            rootGrid.Background = ThemeManager.PanelBgBrush;
        }
    }
}
