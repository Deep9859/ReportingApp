using System;
using System.Windows;
using System.Windows.Media;
using ReportingApp.Properties;

namespace ReportingApp
{
    /// <summary>
    /// Manages application-wide theming.
    /// Uses Tokyo Night color scheme for dark mode.
    /// </summary>
    public static class ThemeManager
    {
        private static bool _isDark = true;

        // Tokyo Night Storm Colors
        private static readonly SolidColorBrush _tokyoNightBg = new(Color.FromRgb(26, 27, 38));
        private static readonly SolidColorBrush _tokyoNightPanelBg = new(Color.FromRgb(22, 22, 30));
        private static readonly SolidColorBrush _tokyoNightBorder = new(Color.FromRgb(41, 46, 66));
        private static readonly SolidColorBrush _tokyoNightText = new(Color.FromRgb(192, 202, 245));
        private static readonly SolidColorBrush _tokyoNightTextMuted = new(Color.FromRgb(86, 95, 137));
        private static readonly SolidColorBrush _tokyoNightBlue = new(Color.FromRgb(122, 162, 247));
        private static readonly SolidColorBrush _tokyoNightPurple = new(Color.FromRgb(157, 124, 216));
        private static readonly SolidColorBrush _tokyoNightCyan = new(Color.FromRgb(125, 207, 255));
        private static readonly SolidColorBrush _tokyoNightGreen = new(Color.FromRgb(158, 206, 106));
        private static readonly SolidColorBrush _tokyoNightYellow = new(Color.FromRgb(224, 175, 104));
        private static readonly SolidColorBrush _tokyoNightRed = new(Color.FromRgb(247, 118, 142));
        private static readonly SolidColorBrush _tokyoNightOrange = new(Color.FromRgb(255, 158, 100));
        private static readonly SolidColorBrush _tokyoNightInputBg = new(Color.FromRgb(31, 35, 53));
        private static readonly SolidColorBrush _tokyoNightSidebarBg = new(Color.FromRgb(22, 22, 30));

        // Light theme brushes (Tokyo Night Light variants)
        private static readonly SolidColorBrush _lightPanelBg = new(Color.FromRgb(247, 248, 252));
        private static readonly SolidColorBrush _lightBorder = new(Color.FromRgb(209, 213, 219));
        private static readonly SolidColorBrush _lightChartBg = new(Color.FromRgb(255, 255, 255));
        private static readonly SolidColorBrush _lightText = new(Color.FromRgb(30, 30, 30));
        private static readonly SolidColorBrush _lightLabel = new(Color.FromRgb(80, 80, 80));
        private static readonly SolidColorBrush _lightMuted = new(Color.FromRgb(150, 150, 150));
        private static readonly SolidColorBrush _lightInputBorder = new(Color.FromRgb(180, 180, 190));
        private static readonly SolidColorBrush _lightWindowBg = new(Color.FromRgb(250, 250, 252));
        private static readonly SolidColorBrush _lightSidebarBg = new(Color.FromRgb(240, 240, 245));
        private static readonly SolidColorBrush _lightHeaderBg = new(Color.FromRgb(245, 245, 250));

        public static event EventHandler? ThemeChanged;

        public static bool IsDark => _isDark;

        public static Brush PanelBgBrush => _isDark ? _tokyoNightPanelBg : _lightPanelBg;

        public static Brush BorderBrush => _isDark ? _tokyoNightBorder : _lightBorder;

        public static Brush ChartBgBrush => _isDark ? _tokyoNightBg : _lightChartBg;

        public static Brush TextBrush => _isDark ? _tokyoNightText : _lightText;

        public static Brush LabelBrush => _isDark ? _tokyoNightBlue : _lightLabel;

        public static Brush MutedTextBrush => _isDark ? _tokyoNightTextMuted : _lightMuted;

        public static Brush InputBorderBrush => _isDark ? _tokyoNightBorder : _lightInputBorder;

        public static Brush AccentBrush => _tokyoNightBlue;

        public static Brush SuccessBrush => _tokyoNightGreen;

        public static Brush DangerBrush => _tokyoNightRed;

        public static Brush WarningBrush => _tokyoNightYellow;

        static ThemeManager()
        {
            _isDark = Settings.Default.IsDarkTheme;
        }

        public static void SetDark(bool isDark)
        {
            if (_isDark == isDark) return;
            
            _isDark = isDark;
            Settings.Default.IsDarkTheme = isDark;
            Settings.Default.Save();
            
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void ToggleTheme()
        {
            SetDark(!_isDark);
        }

        public static void ApplyWindowTheme(Window window)
        {
            if (window == null) return;
            window.Background = _isDark ? _tokyoNightBg : _lightWindowBg;
            ApplyThemeToElement(window);
        }

        private static void ApplyThemeToElement(FrameworkElement element)
        {
            if (element == null) return;

            if (element is System.Windows.Controls.Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    if (child is FrameworkElement fe)
                    {
                        ApplyThemeToElement(fe);
                    }
                }
            }
            else if (element is System.Windows.Controls.ContentControl contentControl && contentControl.Content is FrameworkElement content)
            {
                ApplyThemeToElement(content);
            }
            else if (element is System.Windows.Controls.Decorator decorator && decorator.Child is FrameworkElement decoratorChild)
            {
                ApplyThemeToElement(decoratorChild);
            }
        }

        public static Brush? GetBrush(string key)
        {
            return key switch
            {
                "WindowBg" => _isDark ? _tokyoNightBg : _lightWindowBg,
                "PanelBg" => PanelBgBrush,
                "SidebarBg" => _isDark ? _tokyoNightSidebarBg : _lightSidebarBg,
                "HeaderBg" => _isDark ? _tokyoNightSidebarBg : _lightHeaderBg,
                "BorderMain" => BorderBrush,
                "TextPrimary" => TextBrush,
                "TextSecondary" => LabelBrush,
                "TextMuted" => MutedTextBrush,
                "AccentGreen" => AccentBrush,
                "SuccessColor" => SuccessBrush,
                "DangerColor" => DangerBrush,
                "WarningColor" => WarningBrush,
                _ => null
            };
        }
    }
}
