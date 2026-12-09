using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuantumKat.PluginSDK.Core.Interfaces;

namespace QuantumKat.PluginSDK.Core.Extensions;

/// <summary>
/// Provides extension methods for integrating the Plugin SDK with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Plugin SDK services to the service collection and returns a builder for managing plugins
    /// and maintaining DI consistency between the main application and plugins.
    /// </summary>
    /// <param name="services">The service collection to add Plugin SDK services to.</param>
    /// <param name="configuration">The configuration instance.</param>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A <see cref="PluginSDKBuilder"/> that can be used to configure and manage plugins.</returns>
    public static PluginSDKBuilder AddPluginSDK(
        this IServiceCollection services,
        IConfiguration configuration,
        ILogger logger)
    {
        return AddPluginSDK(services, configuration, logger, null);
    }

    /// <summary>
    /// Adds the Plugin SDK services and optionally loads plugins from the specified assembly paths.
    /// </summary>
    /// <param name="services">The service collection to add Plugin SDK services to.</param>
    /// <param name="configuration">The configuration instance.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="pluginPaths">Optional paths to plugin assemblies to load during registration.</param>
    /// <returns>A <see cref="PluginSDKBuilder"/> that can be used to configure and manage plugins.</returns>
    public static PluginSDKBuilder AddPluginSDK(
        this IServiceCollection services,
        IConfiguration configuration,
        ILogger logger,
        IEnumerable<string>? pluginPaths)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        logger.LogDebug("Registering Plugin SDK services.");
        var sharedServiceProvider = new SharedServiceProvider(services, logger);
        services.AddSingleton<IPluginServiceProvider>(sharedServiceProvider);

        var pluginManager = new PluginManager(sharedServiceProvider, configuration, logger);
        services.AddSingleton(pluginManager);
        services.AddSingleton<IPluginManager>(pluginManager);

        var builder = new PluginSDKBuilder(sharedServiceProvider, pluginManager);
        if (pluginPaths is not null)
        {
            logger.LogDebug("Loading plugin assemblies supplied during Plugin SDK registration.");
            builder.LoadPlugins(pluginPaths);
        }
        else
        {
            logger.LogDebug("Plugin SDK registered without initial plugin assembly paths.");
        }

        return builder;
    }
}

/// <summary>
/// Builder for configuring and managing the Plugin SDK.
/// </summary>
public class PluginSDKBuilder
{
    private readonly IPluginServiceProvider _sharedServiceProvider;
    private readonly PluginManager _pluginManager;

    public PluginSDKBuilder(
        IPluginServiceProvider sharedServiceProvider,
        IConfiguration configuration,
        ILogger logger)
        : this(sharedServiceProvider, new PluginManager(sharedServiceProvider, configuration, logger))
    {
    }

    internal PluginSDKBuilder(IPluginServiceProvider sharedServiceProvider, PluginManager pluginManager)
    {
        _sharedServiceProvider = sharedServiceProvider;
        _pluginManager = pluginManager;
    }

    /// <summary>
    /// Gets the shared service provider instance.
    /// </summary>
    public IPluginServiceProvider SharedServiceProvider => _sharedServiceProvider;

    /// <summary>
    /// Loads plugins from the specified paths, registers their services, and initializes them.
    /// </summary>
    /// <param name="pluginPaths">The paths to the plugin assemblies.</param>
    /// <returns>The current builder instance for method chaining.</returns>
    public PluginSDKBuilder LoadPlugins(IEnumerable<string> pluginPaths)
    {
        _pluginManager.LoadPlugins(pluginPaths);
        return this;
    }

    /// <summary>
    /// Builds the final service provider with all registered services from both the main application and plugins.
    /// </summary>
    /// <returns>The built service provider.</returns>
    public IServiceProvider Build()
    {
        return _sharedServiceProvider.ServiceProvider;
    }

    /// <summary>
    /// Configures additional services before building the service provider.
    /// </summary>
    /// <param name="configureServices">An action to configure additional services.</param>
    /// <returns>The current builder instance for method chaining.</returns>
    public PluginSDKBuilder ConfigureServices(Action<IServiceCollection> configureServices)
    {
        ArgumentNullException.ThrowIfNull(configureServices);
        
        _sharedServiceProvider.RegisterServicesAndRebuild(configureServices);
        return this;
    }
}