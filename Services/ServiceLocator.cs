using System;
using System.Collections.Generic;

namespace ReportingApp.Services
{
    /// <summary>
    /// Simple service locator for dependency injection.
    /// Provides lazy-initialized singleton instances of services.
    /// </summary>
    public static class ServiceLocator
    {
        private static readonly Dictionary<Type, object> _singletons = new();
        private static readonly Dictionary<Type, Func<object>> _factories = new();
        private static bool _initialized;

        /// <summary>
        /// Initializes the service locator with default services.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized) return;

            lock (_singletons)
            {
                if (_initialized) return;

                // Register default services
                RegisterSingleton<IDatabaseService>(() => new DatabaseService());
                RegisterSingleton<IExportService>(() => new ExportService());
                RegisterSingleton<IReportService>(() => new ReportService(Get<IDatabaseService>()));

                _initialized = true;
            }
        }

        /// <summary>
        /// Registers a singleton instance.
        /// </summary>
        public static void RegisterSingleton<TService>(Func<TService> factory) where TService : class
        {
            lock (_singletons)
            {
                _singletons[typeof(TService)] = factory();
            }
        }

        /// <summary>
        /// Registers a factory function.
        /// </summary>
        public static void Register<TService>(Func<TService> factory) where TService : class
        {
            lock (_singletons)
            {
                _factories[typeof(TService)] = () => factory();
            }
        }

        /// <summary>
        /// Gets a service instance (singleton if registered, otherwise creates new).
        /// </summary>
        public static TService Get<TService>() where TService : class
        {
            lock (_singletons)
            {
                // Check singletons first
                if (_singletons.TryGetValue(typeof(TService), out var singleton))
                    return (TService)singleton;

                // Create from factory
                if (_factories.TryGetValue(typeof(TService), out var factory))
                    return (TService)factory();

                throw new InvalidOperationException($"Service {typeof(TService).Name} is not registered");
            }
        }

        /// <summary>
        /// Gets a service or returns default if not registered.
        /// </summary>
        public static TService? TryGet<TService>() where TService : class
        {
            lock (_singletons)
            {
                if (_singletons.TryGetValue(typeof(TService), out var singleton))
                    return (TService)singleton;

                if (_factories.TryGetValue(typeof(TService), out var factory))
                    return (TService)factory();

                return null;
            }
        }

        /// <summary>
        /// Checks if a service is registered.
        /// </summary>
        public static bool IsRegistered<TService>()
        {
            lock (_singletons)
            {
                return _singletons.ContainsKey(typeof(TService)) || 
                       _factories.ContainsKey(typeof(TService));
            }
        }

        /// <summary>
        /// Clears all registrations (useful for testing).
        /// </summary>
        public static void Reset()
        {
            lock (_singletons)
            {
                _factories.Clear();
                _singletons.Clear();
                _initialized = false;
            }
        }
    }
}
