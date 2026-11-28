using System.Text.Json;

namespace Peninsula.Core.Bridge;

/// <summary>
/// Dispatches request messages from the UI to registered handlers and builds the response.
/// Contains no WebView2 or Windows types, so it is unit-testable and reusable on other platforms.
/// </summary>
public sealed class BridgeRouter
{
    private readonly Dictionary<string, Func<JsonElement?, CancellationToken, Task<object?>>> _handlers =
        new(StringComparer.Ordinal);

    /// <summary>Registers an async handler. The returned object is serialized as the response payload.</summary>
    public BridgeRouter Register(string channel, Func<JsonElement?, CancellationToken, Task<object?>> handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        ArgumentNullException.ThrowIfNull(handler);
        if (!_handlers.TryAdd(channel, handler))
        {
            throw new InvalidOperationException($"A handler for channel '{channel}' is already registered.");
        }

        return this;
    }

    /// <summary>Registers a synchronous handler.</summary>
    public BridgeRouter Register(string channel, Func<JsonElement?, object?> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Register(channel, (payload, _) => Task.FromResult(handler(payload)));
    }

    public IReadOnlyCollection<string> Channels => _handlers.Keys;

    /// <summary>
    /// Handles one raw JSON message from the UI. Returns the JSON response to send back,
    /// or <c>null</c> when the message needs no reply (malformed, or not a request).
    /// </summary>
    public async Task<string?> HandleAsync(string rawJson, CancellationToken cancellationToken = default)
    {
        BridgeMessage? request;
        try
        {
            request = JsonSerializer.Deserialize<BridgeMessage>(rawJson, BridgeJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }

        if (request is null || request.Kind != BridgeMessage.KindRequest)
        {
            return null;
        }

        if (!_handlers.TryGetValue(request.Channel, out var handler))
        {
            return Serialize(Failure(request, $"Unknown channel '{request.Channel}'."));
        }

        try
        {
            var result = await handler(request.Payload, cancellationToken).ConfigureAwait(false);
            return Serialize(new BridgeMessage
            {
                Id = request.Id,
                Kind = BridgeMessage.KindResponse,
                Channel = request.Channel,
                Payload = result is null ? null : JsonSerializer.SerializeToElement(result, BridgeJson.Options),
            });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Serialize(Failure(request, ex.Message));
        }
    }

    /// <summary>Builds an unsolicited host-to-UI event message.</summary>
    public static string CreateEvent(string channel, object? payload = null) =>
        Serialize(new BridgeMessage
        {
            Kind = BridgeMessage.KindEvent,
            Channel = channel,
            Payload = payload is null ? null : JsonSerializer.SerializeToElement(payload, BridgeJson.Options),
        });

    private static BridgeMessage Failure(BridgeMessage request, string error) => new()
    {
        Id = request.Id,
        Kind = BridgeMessage.KindResponse,
        Channel = request.Channel,
        Error = error,
    };

    private static string Serialize(BridgeMessage message) =>
        JsonSerializer.Serialize(message, BridgeJson.Options);
}
