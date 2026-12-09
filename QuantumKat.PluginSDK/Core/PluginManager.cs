using Discord;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using QuantumKat.PluginSDK.Core.Interfaces;

namespace QuantumKat.PluginSDK.Core;

/// <summary>
/// Manages the loading, initialization, and lifecycle of plugins.
/// </summary>
public class PluginManager : IPluginManager
{
    private sealed record LoadedPlugin(IPlugin Plugin, PluginLoadContext LoadContext, string Path);

    private readonly List<LoadedPlugin> _loadedPlugins = [];
    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;
    private readonly IPluginServiceProvider _sharedServiceProvider;
    private readonly PluginEventRegistry _eventRegistry;
    private int _registeredPluginCount;
    private int _initializedPluginCount;

    public List<IPlugin> LoadedPlugins => [.. _loadedPlugins.Select(lp => lp.Plugin)];

    /// <summary>
    /// Initializes a new instance of the <see cref="PluginManager"/> class.
    /// </summary>
    /// <param name="sharedServiceProvider">The shared service provider for managing services across the application and plugins.</param>
    /// <param name="configuration">The configuration settings.</param>
    /// <param name="logger">The logger instance.</param>
    public PluginManager(IPluginServiceProvider sharedServiceProvider, IConfiguration configuration, ILogger logger)
    {
        _sharedServiceProvider = sharedServiceProvider ?? throw new ArgumentNullException(nameof(sharedServiceProvider));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _eventRegistry = new PluginEventRegistry(_logger);
        _logger.LogDebug("Plugin manager initialized.");
    }

    private class PluginMetadata
    {
        public required IPlugin Plugin { get; set; }
        public required string Name { get; set; }
        public required string Version { get; set; }
        public required Dictionary<string, List<string>> Dependencies { get; set; }
        public required PluginLoadContext LoadContext { get; set; }
        public required string Path { get; set; }
    }

    /// <summary>
    /// Validates the plugin path.
    /// </summary>
    /// <param name="pluginPath">The plugin assembly file path to validate.</param>
    /// <returns>True if the path is not null, not empty, and the file exists; otherwise, false.</returns>
    private static bool IsValidPluginPath(string pluginPath)
    {
        return !string.IsNullOrWhiteSpace(pluginPath) && File.Exists(pluginPath);
    }

    /// <summary>
    /// Loads and initializes plugins from the specified collection of plugin assembly file paths.
    /// </summary>
    /// <param name="pluginPaths">
    /// An <see cref="IEnumerable{String}"/> containing the file paths to the plugin assemblies to load.
    /// </param>
    /// <remarks>
    /// For each plugin assembly path, this method:
    /// <list type="number">
    /// <item>Creates a new <c>PluginLoadContext</c> for isolation.</item>
    /// <item>Loads the assembly from the specified path.</item>
    /// <item>Searches for a non-abstract type implementing <see cref="IPlugin"/>.</item>
    /// <item>Instantiates each plugin once and resolves dependency order.</item>
    /// <item>Registers services from all resolved plugins and rebuilds the shared service provider.</item>
    /// <item>Initializes plugins in dependency order with the final shared service provider.</item>
    /// </list>
    /// If any step fails, the error is logged and the method continues with the next plugin.
    /// </remarks>
    public void LoadPlugins(IEnumerable<string> pluginPaths, bool throwOnError = false)
    {
        ArgumentNullException.ThrowIfNull(pluginPaths);
        string[] paths = [.. pluginPaths];
        _logger.LogInformation("Loading plugins from {PluginAssemblyCount} assembly paths.", paths.Length);
        var discovered = new List<PluginMetadata>();

        foreach (var pluginDll in paths)
        {
            if (!IsValidPluginPath(pluginDll))
            {
                _logger.LogWarning("Plugin path is null, empty, or does not exist: {pluginPath}", pluginDll);
                if (throwOnError)
                {
                    throw new FileNotFoundException($"Plugin path is null, empty, or does not exist: {pluginDll}");
                }
            }

            try
            {
                _logger.LogDebug("Loading plugin assembly from {PluginPath}.", pluginDll);
                var context = new PluginLoadContext(pluginDll, _logger);
                var assembly = context.LoadFromAssemblyPath(pluginDll);
                var pluginTypes = assembly.GetTypes()
                    .Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract)
                    .ToList();
                _logger.LogDebug("Found {PluginTypeCount} plugin implementation types in {PluginPath}.",
                    pluginTypes.Count, pluginDll);

                if (pluginTypes.Count == 0)
                {
                    _logger.LogWarning("No valid IPlugin implementation found in assembly: {pluginPath}", pluginDll);
                    if (throwOnError)
                    {
                        throw new BadImageFormatException($"No valid IPlugin implementation found in assembly: {pluginDll}");
                    }
                    continue;
                }

                foreach (Type pluginType in pluginTypes)
                {
                    if (Activator.CreateInstance(pluginType) is not IPlugin pluginInstance)
                    {
                        _logger.LogError("Failed to create an instance of plugin type: {plugintype}", pluginType.FullName);
                        if (throwOnError)
                        {
                            throw new InvalidOperationException($"Failed to create an instance of plugin type: {pluginType.FullName}");
                        }
                        continue;
                    }

                    discovered.Add(new PluginMetadata
                    {
                        Plugin = pluginInstance,
                        Name = pluginInstance.Name,
                        Version = pluginInstance.Version,
                        Dependencies = pluginInstance.PluginDependencies ?? [],
                        LoadContext = context,
                        Path = pluginDll
                    });
                    _logger.LogInformation("Discovered plugin {PluginName} version {PluginVersion} in {PluginPath}.",
                        pluginInstance.Name, pluginInstance.Version, pluginDll);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load plugin metadata: {pluginPath}", pluginDll);
                if (throwOnError)
                {
                    throw;
                }
            }
        }

        if (discovered.Count <= 0)
        {
            _logger.LogInformation("No plugins discovered to load.");
            if (throwOnError)
            {
                throw new InvalidOperationException("No plugins discovered to load.");
            }
            return;
        }

        var nameMap = discovered.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        _logger.LogDebug("Resolving dependencies for {PluginCount} discovered plugins.", discovered.Count);

        var sorted = new List<PluginMetadata>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool Visit(PluginMetadata plugin, Stack<string> stack)
        {
            if (visited.Contains(plugin.Name))
                return true;
            if (stack.Contains(plugin.Name))
            {
                _logger.LogError("Circular dependency detected: {cycle}", string.Join(" -> ", stack.Append(plugin.Name)));
                if (throwOnError)
                {
                    throw new InvalidOperationException($"Circular dependency detected: {string.Join(" -> ", stack.Append(plugin.Name))}");
                }
                return false;
            }
            stack.Push(plugin.Name);

            foreach (var dep in plugin.Dependencies)
            {
                _logger.LogDebug("Plugin {PluginName} requires {DependencyName} with version constraints {VersionRequirements}.",
                    plugin.Name, dep.Key, string.Join(", ", dep.Value));
                if (!nameMap.TryGetValue(dep.Key, out var depPlugin))
                {
                    _logger.LogError("Missing dependency: {plugin} requires {dependency}", plugin.Name, dep.Key);
                    if (throwOnError)
                    {
                        throw new InvalidOperationException($"Missing dependency: {plugin.Name} requires {dep.Key}");
                    }
                    return false;
                }
                foreach (var versionReq in dep.Value)
                {
                    if (!CheckVersion(depPlugin.Version, versionReq))
                    {
                        _logger.LogError("Version mismatch: {plugin} requires {dep} {ver}, but found {actual}",
                            plugin.Name, dep.Key, versionReq, depPlugin.Version);
                        if (throwOnError)
                        {
                            throw new InvalidOperationException($"Version mismatch: {plugin.Name} requires {dep.Key} {versionReq}, but found {depPlugin.Version}");
                        }
                        return false;
                    }
                }
                if (!Visit(depPlugin, stack))
                    return false;
            }
            stack.Pop();
            visited.Add(plugin.Name);
            if (!sorted.Contains(plugin))
                sorted.Add(plugin);
            return true;
        }

        foreach (var plugin in discovered)
        {
            if (!Visit(plugin, new Stack<string>()))
            {
                _logger.LogError("Failed to resolve dependencies for plugin: {plugin}", plugin.Name);
                if (throwOnError)
                {
                    throw new InvalidOperationException($"Failed to resolve dependencies for plugin: {plugin.Name}");
                }
                continue;
            }
        }

        _loadedPlugins.AddRange(sorted.Select(meta => new LoadedPlugin(meta.Plugin, meta.LoadContext, meta.Path)));

        _logger.LogInformation("Resolved {LoadedPluginCount} plugins; registering plugin services.", sorted.Count);
        RegisterAllPluginServices();
        InitializePlugins(throwOnError);
        _logger.LogInformation("Plugin loading complete. Registered {LoadedPluginCount} plugins.", _loadedPlugins.Count);
    }

    /// <summary>
    /// Checks if the given <paramref name="actual"/> version string satisfies the specified <paramref name="requirement"/>.
    /// </summary>
    /// <param name="actual">The actual version string to check.</param>
    /// <param name="requirement">
    /// The version requirement string. Supported formats:
    /// <list type="bullet">
    /// <item><description><c>==x.y.z</c>: Equal to version <c>x.y.z</c></description></item>
    /// <item><description><c>&gt;x.y.z</c>: Greater than version <c>x.y.z</c></description></item>
    /// <item><description><c>&lt;x.y.z</c>: Less than version <c>x.y.z</c></description></item>
    /// <item><description><c>&gt;=x.y.z</c>: Greater than or equal to version <c>x.y.z</c></description></item>
    /// <item><description><c>&lt;=x.y.z</c>: Less than or equal to version <c>x.y.z</c></description></item>
    /// <item><description>Empty or whitespace: Always returns <c>true</c></description></item>
    /// </list>
    /// </param>
    /// <returns>
    /// <c>true</c> if <paramref name="actual"/> satisfies the <paramref name="requirement"/>; otherwise, <c>false</c>.
    /// </returns>
    public static bool CheckVersion(string actual, string requirement)
    {
        if (string.IsNullOrWhiteSpace(requirement)) return true;
        if (requirement.StartsWith("=="))
            return actual == requirement[2..];
        if (requirement.StartsWith(">="))
            return string.Compare(actual, requirement[2..], StringComparison.Ordinal) >= 0;
        if (requirement.StartsWith("<="))
            return string.Compare(actual, requirement[2..], StringComparison.Ordinal) <= 0;
        if (requirement.StartsWith(">"))
            return string.Compare(actual, requirement[1..], StringComparison.Ordinal) > 0;
        if (requirement.StartsWith("<"))
            return string.Compare(actual, requirement[1..], StringComparison.Ordinal) < 0;
        return actual == requirement;
    }

    /// <summary>
    /// Registers services from loaded plugins that have not yet registered their services.
    /// After registration, the service provider is rebuilt. Calling this again without loading
    /// additional plugins does not register services or rebuild the provider a second time.
    /// </summary>
    public void RegisterAllPluginServices()
    {
        if (_registeredPluginCount == _loadedPlugins.Count)
        {
            _logger.LogDebug("Plugin services are already registered; skipping service provider rebuild.");
            return;
        }

        var firstUnregisteredPlugin = _registeredPluginCount;
        _logger.LogDebug("Registering services for plugins {FirstPluginIndex} through {LastPluginIndex}.",
            firstUnregisteredPlugin, _loadedPlugins.Count - 1);
        _sharedServiceProvider.RegisterServicesAndRebuild(services =>
        {
            for (var index = firstUnregisteredPlugin; index < _loadedPlugins.Count; index++)
            {
                _logger.LogDebug("Registering services from plugin {PluginName}.", _loadedPlugins[index].Plugin.Name);
                _loadedPlugins[index].Plugin.RegisterServices(services);
            }
        });
        _registeredPluginCount = _loadedPlugins.Count;
        _logger.LogInformation("Registered services from {RegisteredPluginCount} plugins.", _registeredPluginCount);
    }

    private void InitializePlugins(bool throwOnError)
    {
        while (_initializedPluginCount < _loadedPlugins.Count)
        {
            var loadedPlugin = _loadedPlugins[_initializedPluginCount++];
            try
            {
                _logger.LogDebug("Initializing plugin {PluginName}.", loadedPlugin.Plugin.Name);
                var bootstrapContext = new PluginBootstrapContext
                {
                    Configuration = _configuration,
                    Logger = _logger,
                    CoreServices = _sharedServiceProvider.ServiceProvider,
                    PluginDirectory = Path.GetDirectoryName(loadedPlugin.Path) ?? string.Empty,
                    EventRegistry = _eventRegistry,
                    SharedServiceProvider = _sharedServiceProvider
                };
                loadedPlugin.Plugin.Initialize(bootstrapContext);
                _logger.LogInformation("Initialized plugin {PluginName}.", loadedPlugin.Plugin.Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize plugin: {plugin}", loadedPlugin.Plugin.Name);
                if (throwOnError)
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Asynchronously starts all loaded plugins that implement <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation of starting all threaded plugins.</returns>
    public async Task StartAllPluginsAsync(CancellationToken cancellationToken)
    {
        List<IThreadedPlugin> threadedPlugins = [.. _loadedPlugins
            .Select(lp => lp.Plugin)
            .OfType<IThreadedPlugin>()];

        if (threadedPlugins.Count == 0)
        {
            _logger.LogInformation("No threaded plugins to start...");
            return;
        }

        _logger.LogInformation("Starting {ThreadedPluginCount} threaded plugins.", threadedPlugins.Count);
        var tasks = new List<Task>();
        foreach (IThreadedPlugin threadedPlugin in threadedPlugins)
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    _logger.LogDebug("Starting plugin {PluginName}.", threadedPlugin.Name);
                    await threadedPlugin.StartAsync(cancellationToken);
                    _logger.LogInformation("Started plugin {PluginName}.", threadedPlugin.Name);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Plugin '{plugin.Name}' failed to start.", threadedPlugin.Name);
                }
            }, cancellationToken));
        }
        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Asynchronously stops all loaded plugins that implement <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation of stopping all threaded plugins.</returns>
    public async Task StopAllPluginsAsync(CancellationToken cancellationToken)
    {
        List<IThreadedPlugin> threadedPlugins = [.. _loadedPlugins
            .Select(lp => lp.Plugin)
            .OfType<IThreadedPlugin>()];

        if (threadedPlugins.Count == 0)
        {
            _logger.LogInformation("No threaded plugins to stop...");
            return;
        }

        _logger.LogInformation("Stopping {ThreadedPluginCount} threaded plugins.", threadedPlugins.Count);
        var tasks = new List<Task>();
        foreach (IThreadedPlugin threadedPlugin in threadedPlugins)
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    _logger.LogDebug("Stopping plugin {PluginName}.", threadedPlugin.Name);
                    await threadedPlugin.StopAsync(cancellationToken);
                    _logger.LogInformation("Stopped plugin {PluginName}.", threadedPlugin.Name);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Plugin '{plugin.Name}' failed to stop.", threadedPlugin.Name);
                }
            }, cancellationToken));
        }
        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Asynchronously starts a specific plugin that implements <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="plugin">The plugin to start.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task StartPluginAsync(IThreadedPlugin plugin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        try
        {
            _logger.LogDebug("Starting plugin {PluginName}.", plugin.Name);
            await plugin.StartAsync(cancellationToken);
            _logger.LogInformation("Started plugin {PluginName}.", plugin.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Plugin '{plugin.Name}' failed to start.", plugin.Name);
        }
    }

    /// <summary>
    /// Asynchronously stops a specific plugin that implements <see cref="IThreadedPlugin"/>.
    /// </summary>
    /// <param name="plugin">The plugin to stop.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task StopPluginAsync(IThreadedPlugin plugin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        try
        {
            _logger.LogDebug("Stopping plugin {PluginName}.", plugin.Name);
            await plugin.StopAsync(cancellationToken);
            _logger.LogInformation("Stopped plugin {PluginName}.", plugin.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Plugin '{plugin.Name}' failed to stop.", plugin.Name);
        }
    }

    /// <summary>
    /// Dispatches a message to all registered plugin handlers.
    /// </summary>
    /// <param name="message">The <see cref="IMessage"/> to dispatch.</param>
    public async Task DispatchMessageAsync(IMessage message)
    {
        _logger.LogDebug("Dispatching message {MessageId} to plugin handlers.", message.Id);
        await _eventRegistry.DispatchMessageAsync(message);
    }
}

