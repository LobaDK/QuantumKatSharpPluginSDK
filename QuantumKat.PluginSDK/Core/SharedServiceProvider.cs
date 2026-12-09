using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuantumKat.PluginSDK.Core.Interfaces;

namespace QuantumKat.PluginSDK.Core;

/// <summary>
/// Manages a shared service provider that can be rebuilt as plugins register new services.
/// This ensures that both the main application and plugins share the same DI container.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="SharedServiceProvider"/> class.
/// </remarks>
/// <param name="serviceCollection">The service collection to build the service provider from.</param>
public class SharedServiceProvider(IServiceCollection serviceCollection, ILogger? logger = null) : IPluginServiceProvider, IDisposable
{
    private readonly IServiceCollection _serviceCollection = serviceCollection ?? throw new ArgumentNullException(nameof(serviceCollection));
    private readonly ILogger? _logger = logger;
    private IServiceProvider? _serviceProvider;
    private bool _disposed;
    private readonly object _lock = new();

    /// <inheritdoc />
    public IServiceProvider ServiceProvider
    {
        get
        {

            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, nameof(SharedServiceProvider));

                if (_serviceProvider is null)
                {
                    _logger?.LogDebug("Building the initial shared service provider with {ServiceCount} service registrations.",
                        _serviceCollection.Count);
                    _serviceProvider = BuildServiceProvider();
                }

                return _serviceProvider;
            }
        }
    }

    /// <inheritdoc />
    public void RebuildServiceProvider()
    {
        lock (_lock)
        {
            _logger?.LogDebug("Rebuilding the shared service provider.");
            RefreshServiceProvider();
        }
    }

    /// <inheritdoc />
    public void RegisterServicesAndRebuild(Action<IServiceCollection> serviceRegistration)
    {
        ArgumentNullException.ThrowIfNull(serviceRegistration);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(SharedServiceProvider));

            _logger?.LogDebug("Registering services before rebuilding the shared service provider.");
            serviceRegistration(_serviceCollection);
            RefreshServiceProvider();
        }
    }

    /// <summary>
    /// Disposes the current service provider if it implements <see cref="IDisposable"/>.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;

            _logger?.LogDebug("Disposing the shared service provider.");
            if (_serviceProvider is IDisposable disposable)
            {
                disposable.Dispose();
                _serviceProvider = null;
            }

            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }

    private void RefreshServiceProvider()
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(SharedServiceProvider));

        if (_serviceProvider is IDisposable disposable)
        {
            disposable.Dispose();
            _serviceProvider = null;
        }

        _logger?.LogDebug("Building shared service provider with {ServiceCount} service registrations.",
            _serviceCollection.Count);
        _serviceProvider = BuildServiceProvider();
    }

    private IServiceProvider BuildServiceProvider()
    {
        IServiceProvider serviceProvider = _serviceCollection.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _logger?.LogDebug("Shared service provider build completed.");
        return serviceProvider;
    }
}
