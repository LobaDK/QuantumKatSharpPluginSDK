# Discord integration

The SDK includes Discord.NET types and small extension methods. It does not create or start a Discord client.

Add Discord message dispatching to the application that owns the Discord.NET client.

## Message subscription

`IPluginEventRegistry.SubscribeToMessage` registers a named handler for `Discord.IMessage`:

```csharp
public void Initialize(PluginBootstrapContext context)
{
    context.EventRegistry?.SubscribeToMessage(
        "hello",
        message =>
        {
            return Task.FromResult(
                message.Content.StartsWith(
                    "!hello",
                    StringComparison.OrdinalIgnoreCase));
        },
        async message =>
        {
            await message.Channel.SendMessageAsync(
                $"Hello {message.Author.Username}");
        });
}
```

Subscription names are scoped to the calling plugin assembly. The same name can be used by two different plugin assemblies.

```csharp
context.EventRegistry?.UnsubscribeFromMessage("hello");
context.EventRegistry?.ClearAllSubscriptions();
bool subscribed =
    context.EventRegistry?.IsSubscribed("hello") ?? false;
var subscriptions = context.EventRegistry?.GetSubscriptions();
```

To dispatch a Discord message from your host:

```csharp
await pluginManager.DispatchMessageAsync(discordMessage);
```

`DispatchMessageAsync` evaluates predicates sequentially. Exceptions from a predicate or handler are written to `Console` and do not stop dispatch to the remaining handlers.

## IMessage extensions

The SDK provides `IsUserMessage` and `IsFromBot`:

```csharp
using QuantumKat.PluginSDK.Discord.Extensions;

if (message.IsFromBot())
    return;

if (message.IsUserMessage(out IUserMessage? userMessage))
{
    bool hasAttachments = userMessage.Attachments.Count > 0;
}
```

`IsUserMessage` returns `true` only when `IMessage` also implements `IUserMessage`.

`IsFromBot` reads `message.Author.IsBot`.

## IUser extensions

`IUserExtensions.IsClient` requires client initialization:

```csharp
using Discord;
using QuantumKat.PluginSDK.Discord.Extensions;

IUserExtensions.Initialize(discordClient);

if (message.Author.IsClient())
{
    // The author is the bot user's account.
}
```

`Initialize` accepts an `IDiscordClient` and stores it as process-wide static state. Calling `IsClient` before initialization throws `InvalidOperationException`.

## Typical host integration

```csharp
public sealed class DiscordMessageBridge
{
    private readonly IPluginManager _plugins;

    public DiscordMessageBridge(
        IPluginManager plugins,
        DiscordSocketClient client)
    {
        _plugins = plugins;
        IUserExtensions.Initialize(client);
        client.MessageReceived += OnMessageReceived;
    }

    private async Task OnMessageReceived(SocketMessage message)
    {
        await _plugins.DispatchMessageAsync(message);
    }
}
```

Register the client and bridge with the same host service collection before loading plugins if plugins need to resolve them.
