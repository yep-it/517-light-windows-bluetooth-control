using System.IO.Pipes;
using System.Text.Json;

namespace LampRemote.Tests;

/// <summary>Against a real pipe, with a client like Hay Claude.</summary>
public sealed class VoiceLinkTests : IDisposable
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    readonly string name = $"517LightControl.Test.{Guid.NewGuid():N}";
    readonly VoiceLink link;
    readonly List<(string Text, double Sure)> heard = [];
    readonly SemaphoreSlim something = new(0);

    public VoiceLinkTests()
    {
        link = new(name, act => { lock (heard) act(); });
        link.Heard += (text, sure) => { heard.Add((text, sure)); something.Release(); };
        link.Changed += () => something.Release();
        link.Start(["lamp"], ["lamp on", "lamp off"]);
    }

    public void Dispose() => link.Dispose();

    sealed class Client : IDisposable
    {
        readonly NamedPipeClientStream pipe;
        readonly StreamReader reader;
        public Client(string name)
        {
            pipe = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(5000);
            reader = new(pipe);
        }
        public async Task<JsonElement> Read() => JsonDocument.Parse((await reader.ReadLineAsync().WaitAsync(Patience))!).RootElement;
        public async Task Write(string line) => await pipe.WriteAsync(System.Text.Encoding.UTF8.GetBytes(line + "\n"));
        public void Dispose() => pipe.Dispose();
    }

    async Task Until(Func<bool> done)
    {
        var end = DateTime.UtcNow + Patience;
        while (true)
        {
            lock (heard) if (done()) return;
            Assert.True(DateTime.UtcNow < end, "it did not happen");
            await something.WaitAsync(50);
        }
    }

    static string[] Strings(JsonElement e, string property) => [.. e.GetProperty(property).EnumerateArray().Select(x => x.GetString()!)];

    [Fact] public async Task TellsWhatCanBeSaidAndTakesWhatWasHeard()
    {
        using var client = new Client(name);
        var first = await client.Read();
        Assert.Equal(["lamp"], Strings(first, "starts"));
        Assert.Equal(["lamp on", "lamp off"], Strings(first, "phrases"));
        await client.Write("""{"heard":"lamp on","sure":0.93}""");
        await Until(() => heard.Count == 1);
        Assert.Equal(("lamp on", 0.93), heard[0]);
    }

    [Fact] public async Task ChangedSentencesAreSentAndTheSameOnesAreNot()
    {
        using var client = new Client(name);
        await client.Read();
        link.Tell(["lamp"], ["lamp on", "lamp off"]);
        link.Tell(["hey lamp"], ["hey lamp on"]);
        Assert.Equal(["hey lamp on"], Strings(await client.Read(), "phrases"));
    }

    [Fact] public async Task KnowsWhetherSomebodyIsConnectedAndWaitsForTheNextOne()
    {
        Assert.False(link.Connected);
        using (var one = new Client(name)) { await one.Read(); await Until(() => link.Connected); }
        await Until(() => !link.Connected);
        using var two = new Client(name);
        await two.Read();
        await Until(() => link.Connected);
    }

    [Fact] public async Task WordsThatCannotBeSaidAreReported()
    {
        using var client = new Client(name);
        await client.Read();
        await client.Write("""{"unknown":["zorblax"]}""");
        await Until(() => link.CannotSay is ["zorblax"]);
    }

    [Fact] public async Task NonsenseIsIgnoredAndDoesNotEndTheConnection()
    {
        using var client = new Client(name);
        await client.Read();
        foreach (string line in new[] { "", "hello", "[]", "5", "{}", """{"heard":5,"sure":1}""", """{"heard":"lamp on"}""", """{"heard":"lamp on","sure":"x"}""", """{"unknown":[1]}""", """{"unknown":"x"}""" }) await client.Write(line);
        await client.Write("""{"heard":"lamp off","sure":1}""");
        await Until(() => heard.Count > 0);
        Assert.Equal([("lamp off", 1.0)], heard);
    }

    [Fact] public async Task ALineWithoutEndClosesTheConnection()
    {
        using var client = new Client(name);
        await client.Read();
        await Until(() => link.Connected);
        try { await client.Write(new string('x', 100_000)); } catch (IOException) { }
        await Until(() => !link.Connected);
    }

    [Fact] public async Task AfterStoppingNobodyCanConnectUntilItStartsAgain()
    {
        using (var client = new Client(name)) { await client.Read(); link.Stop(); }
        Assert.False(link.Connected);
        using (var late = new NamedPipeClientStream(".", name, PipeDirection.InOut)) Assert.Throws<TimeoutException>(() => late.Connect(300));
        link.Start(["lamp"], ["lamp night"]);
        using var again = new Client(name);
        Assert.Equal(["lamp night"], Strings(await again.Read(), "phrases"));
    }
}
