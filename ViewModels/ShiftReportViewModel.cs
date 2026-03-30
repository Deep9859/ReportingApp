using System;
using System.Data;
using System.Windows.Input;
using System.Threading.Tasks;
using System.Windows;
using ReportingApp.ViewModels;
using ReportingApp.Services;

namespace ReportingApp.ViewModels
{
    /// <summary>
    /// ViewModel for the Shift Report feature.
    /// Demonstrates MVVM pattern with async operations.
    /// </summary>
    public class ShiftReportViewModel : ViewModelBase
    {
        private readonly IReportService _reportService;
        private readonly IExportService _exportService;
        
        private DataTable? _shiftData;
        private DateTime _selectedDate;
        private string _selectedShift = "Shift A";
        private bool _isCurrentShift = true;
        private string _statusText = "";
        private string _timeRange = "";

        public ShiftReportViewModel()
        {
            _reportService = ServiceLocator.Get<IReportService>();
            _exportService = ServiceLocator.Get<IExportService>();
            _selectedDate = DateTime.Today;

            // Initialize commands
            LoadReportCommand = new AsyncRelayCommand(LoadReportAsync, () => !IsBusy);
            ExportExcelCommand = new AsyncRelayCommand(ExportToExcelAsync, () => !IsBusy && HasData);
            ExportPdfCommand = new AsyncRelayCommand(ExportToPdfAsync, () => !IsBusy && HasData);
            RefreshCommand = new RelayCommand(_ => LoadCurrentShift());

            AppLogger.Info("ShiftReportVM", "ViewModel initialized");
        }

        // ═══════════════════════════════════════════════════════════════
        // PROPERTIES
        // ═══════════════════════════════════════════════════════════════

        public DataTable? ShiftData
        {
            get => _shiftData;
            private set
            {
                if (SetProperty(ref _shiftData, value))
                {
                    OnPropertyChanged(nameof(HasData));
                    OnPropertyChanged(nameof(RecordCount));
                }
            }
        }

        public DateTime SelectedDate
        {
            get => _selectedDate;
            set => SetProperty(ref _selectedDate, value);
        }

        public string SelectedShift
        {
            get => _selectedShift;
            set => SetProperty(ref _selectedShift, value);
        }

        public bool IsCurrentShift
        {
            get => _isCurrentShift;
            set
            {
                if (SetProperty(ref _isCurrentShift, value) && value)
                {
                    SelectedShift = _reportService.GetCurrentShiftName();
                }
            }
        }

        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        public string TimeRange
        {
            get => _timeRange;
            set => SetProperty(ref _timeRange, value);
        }

        public bool HasData => ShiftData?.Rows.Count > 0;
        public int RecordCount => ShiftData?.Rows.Count ?? 0;

        // ═══════════════════════════════════════════════════════════════
        // COMMANDS
        // ═══════════════════════════════════════════════════════════════

        public ICommand LoadReportCommand { get; }
        public ICommand ExportExcelCommand { get; }
        public ICommand ExportPdfCommand { get; }
        public ICommand RefreshCommand { get; }

        // ═══════════════════════════════════════════════════════════════
        // METHODS
        // ═══════════════════════════════════════════════════════════════

        private async Task LoadReportAsync()
        {
            try
            {
                IsBusy = true;
                StatusMessage = "Loading shift report...";
                StatusText = "Loading...";

                var shiftName = IsCurrentShift ? _reportService.GetCurrentShiftName() : SelectedShift;
                ShiftData = await _reportService.LoadShiftReportAsync(SelectedDate, shiftName);

                var (start, end) = _reportService.GetShiftTimeBoundaries(SelectedDate, shiftName);
                TimeRange = $"Shift: {start:hh:mm tt} - {end:hh:mm tt}  |  {start:dd-MM-yyyy}";
                
                StatusText = $"[OK] {RecordCount} records for {shiftName}";
                StatusMessage = "Report loaded successfully";

                AppLogger.Info("ShiftReport", $"{RecordCount} records loaded for {shiftName}");
            }
            catch (Exception ex)
            {
                StatusText = "Failed to load shift report";
                StatusMessage = $"Error: {ex.Message}";
                AppLogger.Error("ShiftReport", $"{ex.Message}\n{ex.StackTrace}");
                
                MessageBox.Show(
                    $"Error loading report:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void LoadCurrentShift()
        {
            SelectedShift = _reportService.GetCurrentShiftName();
            IsCurrentShift = true;
            _ = LoadReportAsync();
        }

        private async Task ExportToExcelAsync()
        {
            if (ShiftData == null) return;

            try
            {
                IsBusy = true;
                StatusMessage = "Exporting to Excel...";

                string path = await _exportService.ExportToExcelAsync(
                    ShiftData,
                    $"ShiftReport_{SelectedShift}_{SelectedDate:yyyyMMdd}");

                StatusMessage = "Excel export completed";
                MessageBox.Show($"Report exported to:\n{path}", "Export Complete",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Export", $"Excel export failed: {ex.Message}\n{ex.StackTrace}");
                MessageBox.Show($"Export failed:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task ExportToPdfAsync()
        {
            if (ShiftData == null) return;

            try
            {
                IsBusy = true;
                StatusMessage = "Exporting to PDF...";

                string path = await _exportService.ExportToPdfAsync(
                    ShiftData,
                    $"ShiftReport_{SelectedShift}_{SelectedDate:yyyyMMdd}",
                    $"Shift Report - {SelectedShift} ({SelectedDate:dd-MM-yyyy})");

                StatusMessage = "PDF export completed";
                MessageBox.Show($"Report exported to:\n{path}", "Export Complete",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Export", $"PDF export failed: {ex.Message}\n{ex.StackTrace}");
                MessageBox.Show($"Export failed:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
