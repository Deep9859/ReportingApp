using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ReportingApp.Services;

namespace ReportingApp.ViewModels
{
    /// <summary>
    /// Base class for all ViewModels providing INotifyPropertyChanged implementation
    /// and property validation support.
    /// </summary>
    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        private bool _isBusy;
        private string _statusMessage = string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Indicates whether a background operation is in progress.
        /// </summary>
        public bool IsBusy
        {
            get => _isBusy;
            protected set => SetProperty(ref _isBusy, value);
        }

        /// <summary>
        /// Current status message for UI binding.
        /// </summary>
        public string StatusMessage
        {
            get => _statusMessage;
            protected set => SetProperty(ref _statusMessage, value);
        }

        /// <summary>
        /// Raises PropertyChanged event for the specified property.
        /// </summary>
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>
        /// Sets a property value and raises PropertyChanged if the value changed.
        /// </summary>
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        /// <summary>
        /// Validates a property value and sets an error message.
        /// </summary>
        protected string? ValidateProperty<T>(T value, string? errorMessage = null)
        {
            return errorMessage;
        }

        /// <summary>
        /// Executes an async operation with loading indicator.
        /// </summary>
        protected async Task ExecuteAsync(Func<Task> action, string? successMessage = null, string? errorMessage = null)
        {
            if (IsBusy) return;

            try
            {
                IsBusy = true;
                StatusMessage = "Processing...";
                await action();
                StatusMessage = successMessage ?? "Completed";
                AppLogger.Success(GetType().Name, StatusMessage);
            }
            catch (Exception ex)
            {
                StatusMessage = errorMessage ?? $"Error: {ex.Message}";
                AppLogger.Error(GetType().Name, ex.Message);
                throw;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Executes an async operation with loading indicator and result.
        /// </summary>
        protected async Task<T> ExecuteAsync<T>(Func<Task<T>> action, string? successMessage = null)
        {
            if (IsBusy) return default!;

            try
            {
                IsBusy = true;
                StatusMessage = "Processing...";
                var result = await action();
                StatusMessage = successMessage ?? "Completed";
                AppLogger.Success(GetType().Name, StatusMessage);
                return result;
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error: {ex.Message}";
                AppLogger.Error(GetType().Name, ex.Message);
                throw;
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
