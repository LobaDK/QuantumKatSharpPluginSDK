# Dependency injection

The SDK maintains one Microsoft `IServiceCollection` and rebuilds one shared `IServiceProvider` as host and plugin services are registered.

## Host setup

```csharp
var services = new ServiceCollection();
services.AddSingleton<IMainService, MainService>();

IServiceProvider appServices = services
    .AddPluginSDK(configuration, logger)
    .ConfigureServices(hostServices =>
    {
        hostServices.AddScoped<IRequestService, RequestService>();
    })
    .LoadPlugins(pluginPaths)
    .Build();

var mainService = appServices.GetRequiredService<IMainService>();
var pluginManager = appServices.GetRequiredService<PluginManager>();
var pluginProvider = appServices.GetRequiredService<IPluginServiceProvider>();
```

`ConfigureServices` rebuilds the provider immediately. `LoadPlugins` registers plugin services and rebuilds the provider before initialization.

The overload with plugin paths can load during SDK registration:

```csharp
services.AddPluginSDK(configuration, logger, pluginPaths);
```

## Plugin registration

Register services in `RegisterServices`, not by resolving them during registration:

```csharp
public void RegisterServices(IServiceCollection services)
{
    services.AddSingleton<IPluginService, PluginService>();
    services.AddTransient<IPluginOperation, PluginOperation>();
}
```

After all plugin registrations complete, the SDK initializes plugins with `CoreServices` pointing at the rebuilt provider.

A plugin can resolve host and plugin services during initialization:

```csharp
public void Initialize(PluginBootstrapContext context)
{
    var mainService =
        context.CoreServices.GetRequiredService<IMainService>();
    var pluginService =
        context.CoreServices.GetRequiredService<IPluginService>();
}
```

## Dynamic registration

Use `SharedServiceProvider` only when services must be registered after plugin initialization:

```csharp
context.SharedServiceProvider?.RegisterServicesAndRebuild(services =>
{
    services.AddSingleton<ILatePluginService, LatePluginService>();
});
```

This method modifies the underlying collection and rebuilds the provider. The old provider is disposed before the new provider replaces it.

Avoid repeated provider rebuilds in hot paths. Rebuilding disposes the previous provider and therefore may dispose any services owned by it.

## Provider validation

`SharedServiceProvider` builds providers with:

```csharp
new ServiceProviderOptions
{
    ValidateOnBuild = true,
    ValidateScopes = true,
};
```

Missing constructor dependencies can surface when the provider is rebuilt. Keep plugin service lifetimes appropriate: do not capture scoped services in singleton services.

## Disposal

`SharedServiceProvider` implements `IDisposable`. It disposes the current provider. Repeated rebuilds dispose the previous provider and set it to `null` before constructing the replacement.
