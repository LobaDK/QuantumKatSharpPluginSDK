---
_layout: landing
---

# QuantumKat Plugin SDK

QuantumKat Plugin SDK loads .NET plugin assemblies, resolves declared plugin dependencies, shares a Microsoft dependency-injection container with plugins, and provides optional Discord message subscriptions.

## Start here

1. [Create a plugin](markdown/plugin-interfaces.md)
2. [Understand loading and lifecycle](markdown/plugin-lifecycle.md)
3. [Register and resolve services](markdown/dependency-injection.md)
4. [Use Discord types and message subscriptions](markdown/discord-integration.md)
5. [Review the public surface](markdown/api-reference.md)

## Minimal host setup

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuantumKat.PluginSDK.Core.Extensions;
using QuantumKat.PluginSDK.Core.Interfaces;

IConfiguration configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .Build();

using ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
    builder.AddConsole());

ILogger logger = loggerFactory.CreateLogger("QuantumKat");

var services = new ServiceCollection();
services.AddSingleton<IMainService, MainService>();

IServiceProvider appServices = services
    .AddPluginSDK(configuration, logger)
    .LoadPlugins(["plugins/MyPlugin.dll"])
    .ConfigureServices(hostServices =>
        hostServices.AddSingleton<IAfterLoadService, AfterLoadService>())
    .Build();

var pluginManager = appServices.GetRequiredService<IPluginManager>();
await pluginManager.StartAllPluginsAsync(CancellationToken.None);
```

## Requirements

- The plugin SDK targets .NET 11.
- Plugin assemblies must contain a non-abstract type implementing `IPlugin`.
- Plugins are activated by parameterless construction.
- Plugin load contexts are collectible and use `AssemblyDependencyResolver` for plugin-local dependencies.
- The shared provider validates service scopes and service registrations when it is built.
