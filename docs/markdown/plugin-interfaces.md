# Plugin interfaces

Every plugin implements `IPlugin`. Implementing `IThreadedPlugin` additionally allows the host to start and stop the plugin.

## IPlugin

```csharp
public interface IPlugin
{
    string Name { get; }
    string Description { get; }
    string Version { get; }
    string Author { get; }
    Dictionary<string, List<string>> PluginDependencies { get; }

    void Initialize(PluginBootstrapContext context);
    void RegisterServices(IServiceCollection services);
}
```

`Initialize` and `RegisterServices` have default implementations, so metadata-only plugins do not need to override them.

An implementation should use a stable name and an exact version string. Names are matched case-insensitively for dependency resolution.

```csharp
using Microsoft.Extensions.DependencyInjection;
using QuantumKat.PluginSDK.Core;
using QuantumKat.PluginSDK.Core.Interfaces;

public sealed class ExamplePlugin : IPlugin
{
    public string Name => "ExamplePlugin";
    public string Description => "Demonstrates plugin registration";
    public string Version => "1.0.0";
    public string Author => "Example Author";
    public Dictionary<string, List<string>> PluginDependencies => [];

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IExampleService, ExampleService>();
    }

    public void Initialize(PluginBootstrapContext context)
    {
        context.Logger.LogInformation(
            "{Plugin} loaded from {Directory}",
            Name,
            context.PluginDirectory);

        IConfigurationSection section =
            context.Configuration.GetSection("Plugins:ExamplePlugin");
    }
}
```

## Construction and lifecycle

- A plugin type must be non-abstract and have a usable parameterless constructor.
- `RegisterServices` is called for every resolved plugin before any plugin is initialized.
- `Initialize` is called in dependency order after every plugin's services have been registered and the shared provider has been rebuilt.
- Keep initialization deterministic; do not start long-running work unless the plugin implements `IThreadedPlugin`.
- Store the bootstrap context or derived services only as needed; the SDK does not automatically dispose plugin fields.

## IThreadedPlugin

```csharp
public interface IThreadedPlugin : IPlugin
{
    bool IsRunning { get; }
    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}
```

```csharp
public sealed class WorkerPlugin : IThreadedPlugin
{
    private CancellationTokenSource? _source;
    private Task? _worker;

    public string Name => "WorkerPlugin";
    public string Description => "Runs a background loop";
    public string Version => "1.0.0";
    public string Author => "Example Author";
    public Dictionary<string, List<string>> PluginDependencies => [];
    public bool IsRunning { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (IsRunning)
            return Task.CompletedTask;

        _source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IsRunning = true;
        _worker = RunAsync(_source.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_source is null)
            return;

        await _source.CancelAsync();
        if (_worker is not null)
            await _worker.WaitAsync(cancellationToken);

        _source.Dispose();
        _source = null;
        IsRunning = false;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
        }
    }
}
```

The host catches exceptions raised by `StartAsync` or `StopAsync` and logs them. Update `IsRunning` yourself as part of the plugin implementation.

## Plugin dependencies

Declare dependencies by plugin name. Every entry is a list of constraints; all constraints must match the loaded dependency.

```csharp
public Dictionary<string, List<string>> PluginDependencies => new()
{
    ["CorePlugin"] = [">=1.0.0", "<2.0.0"],
    ["LoggingPlugin"] = ["==1.5.0"],
};
```

Supported requirement forms:

| Requirement | Meaning |
| --- | --- |
| `1.2.3` or `==1.2.3` | Exact match |
| `>=1.2.3` | Lexicographic greater than or equal |
| `<=1.2.3` | Lexicographic less than or equal |
| `>1.2.3` | Lexicographic greater than |
| `<1.2.3` | Lexicographic less than |
| Empty or whitespace | No version constraint |

Version checks use `String.CompareOrdinal`; use consistently formatted numeric versions rather than relying on SemVer parsing.
