# API reference

Use the generated **API** documentation for XML-documented symbols. The summary below covers the public SDK surface and its current behavior.

## Core interfaces

| Type | Purpose |
| --- | --- |
| `IPlugin` | Plugin metadata plus optional initialization and service registration |
| `IThreadedPlugin` | Plugin metadata plus `IsRunning`, `StartAsync`, and `StopAsync` |
| `IPluginManager` | Plugin discovery, loading, starting, stopping, and message dispatch |
| `IPluginServiceProvider` | Access and rebuilding of the shared provider |
| `IPluginEventRegistry` | Named Discord message subscriptions |

## Plugin and lifecycle types

| Type | Key members |
| --- | --- |
| `PluginBootstrapContext` | `Configuration`, `Logger`, `CoreServices`, `SharedServiceProvider`, `PluginDirectory`, `EventRegistry` |
| `PluginManager` | `LoadedPlugins`, `LoadPlugins`, `RegisterAllPluginServices`, start/stop methods, `DispatchMessageAsync` |
| `PluginLoadContext` | Collectible `AssemblyLoadContext` using `AssemblyDependencyResolver` |
| `PluginEventRegistry` | Concurrent subscription storage and message dispatch |
| `SharedServiceProvider` | Shared `IServiceCollection` and rebuilt `IServiceProvider` |

## Builder and service collection

```csharp
public static PluginSDKBuilder AddPluginSDK(
    this IServiceCollection services,
    IConfiguration configuration,
    ILogger logger);

public static PluginSDKBuilder AddPluginSDK(
    this IServiceCollection services,
    IConfiguration configuration,
    ILogger logger,
    IEnumerable<string>? pluginPaths);
```

`PluginSDKBuilder` exposes:

- `SharedServiceProvider`
- `LoadPlugins(IEnumerable<string>)`
- `ConfigureServices(Action<IServiceCollection>)`
- `Build()`

`LoadPlugins` returns the builder for chaining. `Build` returns the shared provider.

## IPluginManager methods

```csharp
List<IPlugin> LoadedPlugins { get; }

void LoadPlugins(
    IEnumerable<string> pluginPaths,
    bool throwOnError = false);

void RegisterAllPluginServices();

Task StartAllPluginsAsync(CancellationToken cancellationToken);
Task StopAllPluginsAsync(CancellationToken cancellationToken);
Task StartPluginAsync(
    IThreadedPlugin plugin,
    CancellationToken cancellationToken);
Task StopPluginAsync(
    IThreadedPlugin plugin,
    CancellationToken cancellationToken);

Task DispatchMessageAsync(IMessage message);
```

## IPluginServiceProvider methods

```csharp
IServiceProvider ServiceProvider { get; }
void RebuildServiceProvider();
void RegisterServicesAndRebuild(
    Action<IServiceCollection> serviceRegistration);
```

Rebuilding replaces and disposes the existing provider.

## IPluginEventRegistry methods

```csharp
void SubscribeToMessage(
    string name,
    Func<IMessage, Task<bool>> predicate,
    Func<IMessage, Task> handler);

void UnsubscribeFromMessage(string name);
void ClearAllSubscriptions();
bool IsSubscribed(string name);
Dictionary<string, (
    Func<IMessage, Task<bool>> predicate,
    Func<IMessage, Task> handler)> GetSubscriptions();
```

Subscription namespaces are based on the calling assembly. `DispatchMessageAsync` is implemented by `PluginEventRegistry` and invoked through `PluginManager`.

## Discord extensions

| Member | Behavior |
| --- | --- |
| `IMessage.IsUserMessage(out IUserMessage? userMessage)` | Reports and returns typed user messages |
| `IMessage.IsFromBot()` | Tests `message.Author.IsBot` |
| `IUser.Initialize(IDiscordClient client)` | Sets the static client used by `IsClient` |
| `IUser.IsClient()` | Compares the user ID with `client.CurrentUser.Id` |

## Version constraints

`PluginManager.CheckVersion` supports exact, `==`, `>`, `<`, `>=`, and `<=` requirements. Unknown operators are treated as exact requirements. The implementation uses ordinal string comparison, not a NuGet or SemVer parser.
