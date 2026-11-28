using System.Text.Json;
using Peninsula.Core.Bridge;

namespace Peninsula.Core.Tests;

public class BridgeRouterTests
{
    private static string Request(string channel, string? payloadJson = null, string id = "1") =>
        payloadJson is null
            ? $$"""{"id":"{{id}}","kind":"request","channel":"{{channel}}"}"""
            : $$"""{"id":"{{id}}","kind":"request","channel":"{{channel}}","payload":{{payloadJson}}}""";

    private static BridgeMessage Parse(string? json) =>
        JsonSerializer.Deserialize<BridgeMessage>(json!, BridgeJson.Options)!;

    [Fact]
    public async Task Returns_handler_result_as_response_payload()
    {
        var router = new BridgeRouter().Register("echo", payload => new { got = payload!.Value.GetProperty("n").GetInt32() });

        var response = Parse(await router.HandleAsync(Request("echo", """{"n":42}""")));

        Assert.Equal("response", response.Kind);
        Assert.Equal("1", response.Id);
        Assert.Equal("echo", response.Channel);
        Assert.Null(response.Error);
        Assert.Equal(42, response.Payload!.Value.GetProperty("got").GetInt32());
    }

    [Fact]
    public async Task Unknown_channel_returns_error_response()
    {
        var response = Parse(await new BridgeRouter().HandleAsync(Request("nope", id: "7")));

        Assert.Equal("7", response.Id);
        Assert.Contains("nope", response.Error);
    }

    [Fact]
    public async Task Handler_exception_becomes_error_response()
    {
        var router = new BridgeRouter().Register("boom", _ => throw new InvalidOperationException("kaboom"));

        var response = Parse(await router.HandleAsync(Request("boom")));

        Assert.Equal("kaboom", response.Error);
    }

    [Fact]
    public async Task Malformed_json_is_ignored()
    {
        Assert.Null(await new BridgeRouter().HandleAsync("{not json"));
    }

    [Fact]
    public async Task Non_request_messages_are_ignored()
    {
        var router = new BridgeRouter().Register("x", _ => null);

        Assert.Null(await router.HandleAsync("""{"kind":"event","channel":"x"}"""));
    }

    [Fact]
    public void Registering_a_channel_twice_throws()
    {
        var router = new BridgeRouter().Register("dup", _ => null);

        Assert.Throws<InvalidOperationException>(() => router.Register("dup", _ => null));
    }

    [Fact]
    public void CreateEvent_builds_an_event_without_an_id()
    {
        var message = Parse(BridgeRouter.CreateEvent("host.fullscreenChanged", new { active = true }));

        Assert.Equal("event", message.Kind);
        Assert.Null(message.Id);
        Assert.True(message.Payload!.Value.GetProperty("active").GetBoolean());
    }
}
