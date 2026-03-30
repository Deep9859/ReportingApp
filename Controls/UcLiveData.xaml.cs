using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Data.SqlClient;
using ReportingApp.Properties;
using ReportingApp.Services;

namespace ReportingApp.Controls
{
    public partial class UcLiveData : UserControl
    {
        private DataTable? _liveData;
        private readonly DispatcherTimer _timer = new();
        private bool _isThemeSubscribed;
        
        // Colors for live strip tags
        private readonly string[] _tagColors = new[]
        {
            "#7aa2f7", // Blue
            "#9ece6a", // Green
            "#e0af68", // Yellow
            "#f7768e", // Red
            "#9d7cd8", // Purple
            "#7dcfff", // Cyan
            "#ff9e64", // Orange
            "#bb9af7", // Pink
            "#60a5fa", // Light Blue
            "#34d399", // Emerald
        };

        public UcLiveData()
        {
            InitializeComponent();
            Unloaded += UserControl_Unloaded;
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyTheme();
            SubscribeTheme();
            lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");
            
            cmbRefreshInterval.SelectionChanged += CmbRefreshInterval_SelectionChanged;
            SetRefreshInterval();
            
            _timer.Tick += Timer_Tick;
            _timer.Start();
            
            LoadLiveData();
        }

        private void UserControl_Unloaded(object? sender, RoutedEventArgs e)
        {
            _timer.Stop();
            _timer.Tick -= Timer_Tick;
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
            // Theme will be applied through the XAML resources
        }

        private void CmbRefreshInterval_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SetRefreshInterval();
        }

        private void SetRefreshInterval()
        {
            int seconds = cmbRefreshInterval.SelectedIndex switch
            {
                0 => 5,
                1 => 10,
                2 => 30,
                3 => 60,
                4 => 300,
                _ => 10
            };
            _timer.Interval = TimeSpan.FromSeconds(seconds);
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            LoadLiveData();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadLiveData();
        }

        private void LoadLiveData()
        {
            try
            {
                string tableName = Settings.Default.SqlTableName?.Trim() ?? "";
                string cs = MainWindow.BuildConnectionString();

                if (string.IsNullOrWhiteSpace(cs) || !MainWindow.IsSafeSqlIdentifier(tableName))
                {
                    lblStatus.Text = "SQL settings incomplete";
                    lblConnectionStatus.Text = "Disconnected";
                    lblConnectionStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                    lblNoData.Visibility = Visibility.Visible;
                    return;
                }

                using SqlConnection conn = new(cs);
                conn.Open();

                // Get most recent data (last 1 record for live values)
                string query = $"SELECT TOP 100 * FROM {tableName} ORDER BY 1 DESC";
                
                _liveData = new DataTable();
                using (SqlCommand cmd = new(query, conn))
                using (SqlDataAdapter da = new(cmd))
                {
                    da.Fill(_liveData);
                }

                dgLiveData.ItemsSource = _liveData.DefaultView;
                
                // Update Live Strip with latest values
                UpdateLiveStrip();
                
                lblNoData.Visibility = _liveData.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                lblStatus.Text = $"[OK] {_liveData.Rows.Count} records";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(158, 206, 106));
                lblConnectionStatus.Text = "Connected";
                lblConnectionStatus.Foreground = new SolidColorBrush(Color.FromRgb(158, 206, 106));
                lblLastUpdate.Text = $"Last Update: {DateTime.Now:hh:mm:ss tt}";
                lblTime.Text = DateTime.Now.ToString("dd-MM-yyyy hh:mm:ss tt");

                AppLogger.Info("LiveData", $"{_liveData.Rows.Count} records loaded");
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Error: {ex.Message}";
                lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                lblConnectionStatus.Text = "Connection Failed";
                lblConnectionStatus.Foreground = new SolidColorBrush(Color.FromRgb(247, 118, 142));
                lblNoData.Visibility = Visibility.Visible;
                AppLogger.Error("LiveData", ex.Message);
            }
        }

        private void UpdateLiveStrip()
        {
            liveStripPanel.Children.Clear();
            
            if (_liveData == null || _liveData.Rows.Count == 0 || _liveData.Columns.Count == 0)
                return;

            DataRow latestRow = _liveData.Rows[0];
            int colorIndex = 0;

            foreach (DataColumn col in _liveData.Columns)
            {
                if (col.DataType == typeof(DateTime))
                    continue;

                string tagName = col.ColumnName;
                string tagValue = latestRow[col] == DBNull.Value ? "--" : latestRow[col].ToString() ?? "--";
                
                if (col.DataType == typeof(decimal) || col.DataType == typeof(double) ||
                    col.DataType == typeof(float) || col.DataType == typeof(int))
                {
                    if (latestRow[col] != DBNull.Value)
                    {
                        double val = Convert.ToDouble(latestRow[col]);
                        tagValue = val.ToString("F2");
                    }
                }

                string accentColor = _tagColors[colorIndex % _tagColors.Length];
                colorIndex++;
                string sensorType = DetectSensorType(tagName);

                Border cardBorder = new()
                {
                    MinWidth = 130,
                    MaxWidth = 180,
                    Height = 76,
                    Margin = new Thickness(8, 0, 8, 0),
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)) { Opacity = 0.3 },
                    ClipToBounds = true,
                    Background = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop((Color)ColorConverter.ConvertFromString("#1a1f3a"), 0),
                            new GradientStop((Color)ColorConverter.ConvertFromString("#0f1429"), 1)
                        },
                        new Point(0, 0), new Point(0, 1)),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = (Color)ColorConverter.ConvertFromString(accentColor),
                        Direction = 270, ShadowDepth = 5, BlurRadius = 12, Opacity = 0.3
                    }
                };

                Grid cardGrid = new();
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                // Top accent bar with animation
                Border accentBar = new()
                {
                    Height = 3,
                    Background = new LinearGradientBrush(
                        new GradientStopCollection
                        {
                            new GradientStop((Color)ColorConverter.ConvertFromString(accentColor), 0),
                            new GradientStop((Color)ColorConverter.ConvertFromString(accentColor), 1)
                        },
                        new Point(0, 0), new Point(1, 0)),
                    VerticalAlignment = VerticalAlignment.Top,
                    CornerRadius = new CornerRadius(12, 12, 0, 0)
                };
                Grid.SetRowSpan(accentBar, 2);
                cardGrid.Children.Add(accentBar);

                // Sensor type icon
                string icon = sensorType switch
                {
                    "temp" => "\U0001f321",
                    "flow" => "\U0001f4a8",
                    "pressure" => "\U0001f4c8",
                    "rpm" => "\u26a1",
                    "ph" => "\U0001f9ea",
                    "vibration" => "\U0001f4f3",
                    _ => "\U0001f4ca"
                };

                TextBlock nameText = new()
                {
                    Text = $"{icon} {tagName.ToUpper()}",
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7aa2f7")),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(4, 0, 4, 2),
                    Opacity = 0.8,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 160
                };
                Grid.SetRow(nameText, 0);
                cardGrid.Children.Add(nameText);

                TextBlock valueText = new()
                {
                    Text = tagValue,
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(4, 2, 4, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 170,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = (Color)ColorConverter.ConvertFromString(accentColor),
                        Direction = 0, ShadowDepth = 0, BlurRadius = 10, Opacity = 0.6
                    }
                };
                Grid.SetRow(valueText, 1);
                cardGrid.Children.Add(valueText);

                cardBorder.Child = cardGrid;
                liveStripPanel.Children.Add(cardBorder);

                // Apply sensor-type animation
                ApplySensorAnimation(cardBorder, accentBar, valueText, accentColor, sensorType);
            }
        }

        private string DetectSensorType(string name)
        {
            string n = name.ToLower();
            if (n.Contains("temp") || n.Contains("thermo")) return "temp";
            if (n.Contains("flow") || n.Contains("rate")) return "flow";
            if (n.Contains("press") || n.Contains("psi") || n.Contains("bar")) return "pressure";
            if (n.Contains("rpm") || n.Contains("speed") || n.Contains("freq")) return "rpm";
            if (n.Contains("ph") || n.Contains("acid") || n.Contains("conc")) return "ph";
            if (n.Contains("vib") || n.Contains("accel") || n.Contains("shake")) return "vibration";
            return "generic";
        }

        private void ApplySensorAnimation(Border card, Border accentBar, TextBlock valueText, string color, string sensorType)
        {
            Color clr = (Color)ColorConverter.ConvertFromString(color);

            switch (sensorType)
            {
                case "temp":
                    // Pulsing glow - warm breathing effect
                    var tempAnim = new DoubleAnimation
                    {
                        From = 0.2, To = 0.6, Duration = TimeSpan.FromSeconds(2),
                        AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    accentBar.BeginAnimation(UIElement.OpacityProperty, tempAnim);
                    break;

                case "flow":
                    // Wave shimmer - horizontal sweep
                    var flowBrush = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0), EndPoint = new Point(1, 0)
                    };
                    flowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, clr.R, clr.G, clr.B), 0));
                    flowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(60, clr.R, clr.G, clr.B), 0.5));
                    flowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, clr.R, clr.G, clr.B), 1));
                    accentBar.Background = flowBrush;

                    var flowAnim = new PointAnimation
                    {
                        From = new Point(-1, 0), To = new Point(2, 0),
                        Duration = TimeSpan.FromSeconds(3),
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    flowBrush.BeginAnimation(LinearGradientBrush.StartPointProperty, flowAnim);
                    var flowAnim2 = new PointAnimation
                    {
                        From = new Point(0, 0), To = new Point(3, 0),
                        Duration = TimeSpan.FromSeconds(3),
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    flowBrush.BeginAnimation(LinearGradientBrush.EndPointProperty, flowAnim2);
                    break;

                case "pressure":
                    // Heartbeat scale - quick double pump
                    var pressStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
                    var scaleTrans = new ScaleTransform(1, 1);
                    card.RenderTransform = scaleTrans;
                    card.RenderTransformOrigin = new Point(0.5, 0.5);

                    var animY = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.5) };
                    animY.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0))));
                    animY.KeyFrames.Add(new EasingDoubleKeyFrame(1.04, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.15))));
                    animY.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.3))));
                    animY.KeyFrames.Add(new EasingDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.45))));
                    animY.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.6))));
                    Storyboard.SetTarget(animY, card);
                    Storyboard.SetTargetProperty(animY, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
                    pressStoryboard.Children.Add(animY);
                    pressStoryboard.Begin();
                    break;

                case "rpm":
                    // Continuous rotation indicator dot
                    var rpmDot = new System.Windows.Shapes.Ellipse
                    {
                        Width = 6, Height = 6,
                        Fill = new SolidColorBrush(clr),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 8, 8, 0)
                    };
                    var rpmRotate = new RotateTransform();
                    rpmDot.RenderTransform = rpmRotate;
                    rpmDot.RenderTransformOrigin = new Point(0.5, 0.5);
                    ((Grid)card.Child).Children.Add(rpmDot);

                    var rotAnim = new DoubleAnimation
                    {
                        From = 0, To = 360, Duration = TimeSpan.FromSeconds(1.5),
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    rpmRotate.BeginAnimation(RotateTransform.AngleProperty, rotAnim);
                    break;

                case "ph":
                    // Gentle color shift on value text
                    var phColorAnim = new ColorAnimation
                    {
                        From = clr,
                        To = Color.FromRgb(
                            (byte)Math.Min(255, clr.R + 40),
                            (byte)Math.Min(255, clr.G + 40),
                            (byte)Math.Min(255, clr.B + 40)),
                        Duration = TimeSpan.FromSeconds(3),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    valueText.Foreground.BeginAnimation(SolidColorBrush.ColorProperty, phColorAnim);
                    break;

                case "vibration":
                    // Shake/tremor effect
                    var vibTrans = new TranslateTransform();
                    card.RenderTransform = vibTrans;

                    var vibX = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.4), RepeatBehavior = RepeatBehavior.Forever };
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0))));
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(-1.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.05))));
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.1))));
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(-1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.15))));
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.2))));
                    vibX.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.25))));
                    Storyboard.SetTarget(vibX, card);
                    Storyboard.SetTargetProperty(vibX, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));
                    var vibStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
                    vibStoryboard.Children.Add(vibX);
                    vibStoryboard.Begin();
                    break;

                default:
                    // Generic gentle pulse
                    var genAnim = new DoubleAnimation
                    {
                        From = 0.15, To = 0.45, Duration = TimeSpan.FromSeconds(2.5),
                        AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    accentBar.BeginAnimation(UIElement.OpacityProperty, genAnim);
                    break;
            }
        }

        // ─── Auto Generate Column — Equal Space, Center, Bold, 2 Decimal ─
        private void DgLiveData_AutoGeneratingColumn(object sender,
            DataGridAutoGeneratingColumnEventArgs e)
        {
            e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);

            if (e.Column is DataGridTextColumn textColumn)
            {
                Type dataType = e.PropertyType;
                if (dataType == typeof(decimal) || dataType == typeof(double) ||
                    dataType == typeof(float))
                {
                    textColumn.Binding = new Binding(e.PropertyName)
                    { StringFormat = "F2" };
                }

                Style elementStyle = new(typeof(TextBlock));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.TextAlignmentProperty, TextAlignment.Center));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.FontWeightProperty, FontWeights.Bold));
                elementStyle.Setters.Add(new Setter(
                    TextBlock.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center));
                textColumn.ElementStyle = elementStyle;
            }
        }

        // ─── Style Rows in DataGrid ──────────────────
        private void DgLiveData_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            if (_liveData == null || _liveData.Rows.Count == 0) return;

            // Normal rows - Tokyo Night
            e.Row.Foreground = new SolidColorBrush(Color.FromRgb(192, 202, 245));
            e.Row.FontWeight = FontWeights.Bold;
            e.Row.FontSize = 12;
            e.Row.Background = e.Row.GetIndex() % 2 == 1
                ? new SolidColorBrush(Color.FromRgb(22, 22, 30))
                : new SolidColorBrush(Color.FromRgb(26, 27, 38));
        }
    }
}