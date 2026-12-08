using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuantumKat.PluginSDK.Core;
using QuantumKat.PluginSDK.Core.Extensions;
using QuantumKat.PluginSDK.Core.Interfaces;
using Tests.Helpers;

namespace Tests;

public class ServiceCollectionExtensionsTests
{

    [Fact]
    public void AddPluginServices_ShouldRegisterServices()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        var logger = new LoggerFactory().CreateLogger("TestLogger");

        // Act
        var result = services.AddPluginSDK(configuration, logger);

        // Assert
        Assert.NotNull(result);
        Assert.NotEmpty(services);
    }

    [Fact]
    public void AddPluginSDK_WithPluginPaths_UsesRegisteredManagerToLoadPlugins()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        var logger = new LoggerFactory().CreateLogger("TestLogger");
        var pluginPath = PluginCompiler.CreatePluginAssembly("BuilderLoadedPlugin", "1.0.0");

        var provider = services.AddPluginSDK(configuration, logger, [pluginPath]).Build();

        var registeredManager = provider.GetRequiredService<PluginManager>();
        var interfaceManager = provider.GetRequiredService<IPluginManager>();

        Assert.Same(registeredManager, interfaceManager);
        Assert.Contains(registeredManager.LoadedPlugins, plugin => plugin.Name == "BuilderLoadedPlugin");
    }
}
