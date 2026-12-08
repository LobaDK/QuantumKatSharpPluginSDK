using Discord;

namespace QuantumKat.PluginSDK.Core.Interfaces;

/// <summary>
/// Defines the contract for managing the loading, initialization, and lifecycle of plugins.
/// </summary>
public interface IPluginManager
{
    public List<IPlugin> LoadedPlugins { get; }
    
    /// <summary>
    /// Loads plugins from the specified assembly paths, registers their services, then initializes them
    /// in dependency order.
    /// </summary>
    /// <param name="pluginPaths">
    /// An <see cref="IEnumerable{String}"/> containing the file paths to the plugin assemblies to load.
    /// </param>
    void LoadPlugins(IEnumerable<string> pluginPaths, bool throwOnError = true);

    /// <summary>
    /// Registers services from any loaded plugins that have not yet registered their services.
    /// This is normally performed by <see cref="LoadPlugins"/> and is safe to call again.
    /// </summary>
    void RegisterAllPluginServices();

    /// <summary>
    /// Asynchronously starts all loaded plugins that implement <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation of starting all threaded plugins.</returns>
    Task StartAllPluginsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously stops all loaded plugins that implement <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation of stopping all threaded plugins.</returns>
    Task StopAllPluginsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously starts a specific plugin that implements <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="plugin">The plugin to start.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task StartPluginAsync(IThreadedPlugin plugin, CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously stops a specific plugin that implements <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="plugin">The plugin to stop.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task StopPluginAsync(IThreadedPlugin plugin, CancellationToken cancellationToken);

    /// <summary>
    /// Dispatches a message to all registered plugin handlers.
    /// </summary>
    /// <param name="message">The <see cref="IMessage"/> to dispatch.</param>
    Task DispatchMessageAsync(IMessage message);
}
