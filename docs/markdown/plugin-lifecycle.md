# Plugin loading and lifecycle

`PluginManager` discovers assemblies, resolves dependencies, registers plugin services, initializes plugins, and starts or stops threaded plugins.

## Loading

```csharp
var pluginManager = appServices.GetRequiredService<IPluginManager>();

pluginManager.LoadPlugins(
    ["plugins/DatabasePlugin.dll", "plugins/WorkerPlugin.dll"],
    throwOnError: true);
```

By default `throwOnError` is `false`. Invalid paths and load failures are logged and skipped.

For `throwOnError: true`, loading throws for:

- A missing or nonexistent assembly path.
- An assembly with no concrete `IPlugin` implementation.
- A plugin that cannot be constructed.
- Missing or incompatible dependencies.
- Circular dependencies.
- Initialization failures.

When strict loading is enabled, failures stop the load operation rather than being skipped.

## Loading sequence

1. Each assembly is loaded in a new collectible `AssemblyLoadContext`.
2. All non-abstract types implementing `IPlugin` are instantiated once.
3. Plugin names and versions are collected.
4. Dependencies are checked and plugins are ordered so dependencies appear before dependents.
5. `RegisterServices` is called for all resolved plugins.
6. The shared provider is rebuilt once for that registration pass.
7. `Initialize` is called for each plugin in the resolved order.

For plugin-local dependency resolution, deploy the plugin DLL beside its `.deps.json` file and runtime dependency DLLs. The SDK's `AssemblyDependencyResolver` uses that manifest to locate dependencies; copying only the plugin DLL is not sufficient. The bot's build target stages built-in plugins and their runtime files in separate subdirectories.

Assemblies are not unloaded through a public SDK API. `PluginLoadContext` is collectible, but no unload method or lifecycle disposal method is currently exposed.

## Bootstrap context

```csharp
public sealed class PluginBootstrapContext
{
    public required IConfiguration Configuration { get; init; }
    public required ILogger Logger { get; init; }
    public required IServiceProvider CoreServices { get; init; }
    public IPluginServiceProvider? SharedServiceProvider { get; init; }
    public required string PluginDirectory { get; init; }
    public IPluginEventRegistry? EventRegistry { get; init; }
}
```

- `Configuration` is the host configuration instance.
- `Logger` is the host-provided logger; it is not typed to the plugin.
- `CoreServices` is the rebuilt shared provider.
- `PluginDirectory` is the directory containing the plugin assembly.
- `SharedServiceProvider` can register services and rebuild the provider.
- `EventRegistry` can register Discord `IMessage` predicates and handlers.

The SDK writes plugin discovery, dependency resolution, service registration, initialization, lifecycle, assembly resolution, and event-dispatch diagnostics through the host-provided `ILogger`. Lifecycle events and failures are logged at information/warning/error levels; detailed resolution and dispatch steps use debug level. Configure the host logging provider to allow `Debug` if those detailed messages are needed.

## Threaded plugin lifecycle

```csharp
await pluginManager.StartAllPluginsAsync(hostCancellation.Token);

// Later
await pluginManager.StopAllPluginsAsync(hostCancellation.Token);
```

These methods find loaded plugins implementing `IThreadedPlugin` and invoke start or stop concurrently.

For an individual plugin:

```csharp
IThreadedPlugin worker =
    pluginManager.LoadedPlugins.OfType<IThreadedPlugin>()
        .Single(plugin => plugin.Name == "WorkerPlugin");

await pluginManager.StartPluginAsync(worker, CancellationToken.None);
await pluginManager.StopPluginAsync(worker, CancellationToken.None);
```

The SDK catches and logs start/stop exceptions; it does not rethrow them.

## Registration and initialization behavior

`RegisterAllPluginServices()` is safe to call repeatedly. It registers only plugins that have not yet registered services and rebuilds the provider once for the registration pass.

Plugin initialization is tracked so calling `LoadPlugins` again does not rerun initialization for plugins already initialized.
