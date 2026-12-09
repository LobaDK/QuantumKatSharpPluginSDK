using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.Logging;

namespace QuantumKat.PluginSDK.Core;

/// <summary>
/// Represents a custom assembly load context for loading plugin assemblies.
/// </summary>
/// <remarks>
/// This context is used to load plugin assemblies from a specified path, allowing for dynamic loading
/// and isolation of plugin dependencies. It resolves assembly dependencies using the provided path.
/// </remarks>
public class PluginLoadContext(string pluginPath, ILogger? logger = null) : AssemblyLoadContext(true)
{
    private readonly AssemblyDependencyResolver _resolver = new(pluginPath);
    private readonly ILogger? _logger = logger;

    /// <summary>
    /// Loads the assembly with the specified <paramref name="assemblyName"/>.
    /// </summary>
    /// <param name="assemblyName">The name of the assembly to load.</param>
    /// <returns>
    /// The loaded <see cref="Assembly"/> if the assembly is found; otherwise, <c>null</c>.
    /// </returns>
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Always prefer already-loaded assemblies (e.g., the shared SDK) from the default context
        var defaultAssembly = Default.Assemblies
            .FirstOrDefault(a => string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));
        if (defaultAssembly != null)
        {
            _logger?.LogDebug("Resolved plugin dependency {AssemblyName} from the default load context.", assemblyName);
            return defaultAssembly;
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        if (assemblyPath is not null)
        {
            _logger?.LogDebug("Resolved plugin dependency {AssemblyName} to {AssemblyPath}.", assemblyName, assemblyPath);
        }
        else
        {
            _logger?.LogDebug("No plugin-local dependency found for {AssemblyName}; deferring resolution.", assemblyName);
        }

        return assemblyPath != null ? LoadFromAssemblyPath(assemblyPath) : null;
    }
}