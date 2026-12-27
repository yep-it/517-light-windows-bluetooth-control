using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace LampRemote;

/// <summary>
/// Lets another program of the same Windows user listen for the commands, so that only one of them keeps the microphone open.
/// A named pipe with one JSON object per line. To the listener: {"app", "starts", "phrases"}, again after every change.
/// From it: {"heard": phrase, "sure": 0 to 1} and {"unknown": [words it does not know]}.
/// </summary>
/// <param name="post">Runs something later on the thread that uses this class.</param>
public sealed class VoiceLink(string pipeName, Action<Action> post) : IDisposable
{
    public const string PipeName = "517LightControl.Voice";
    const int LongestLine = 20_000;

    sealed class Session
    {
        public readonly CancellationTokenSource End = new();
        public readonly SemaphoreSlim Writing = new(1);
        public NamedPipeServerStream? Pipe;
        public volatile byte[] Message = [];
    }

    Session? session;

    public bool Connected { get; private set; }
    public IReadOnlyList<string> CannotSay { get; private set; } = [];

    public event Action? Changed;
    public event Action<string, double>? Heard;

    public void Start(IReadOnlyList<string> starts, IReadOnlyCollection<string> phrases)
    {
        Stop();
        var mine = session = new() { Message = Line(starts, phrases) };
        Task.Run(() => Serve(mine));
    }

    /// <summary>What can be said now. Sent only if it is different.</summary>
    public void Tell(IReadOnlyList<string> starts, IReadOnlyCollection<string> phrases)
    {
        if (session is not { } s || Line(starts, phrases) is var message && message.AsSpan().SequenceEqual(s.Message)) return;
        s.Message = message;
        CannotSay = [];
        if (s.Pipe is { IsConnected: true } pipe) _ = Send(s, pipe);
    }

    public void Stop()
    {
        if (session is not { } s) return;
        session = null;
        s.End.Cancel();
        s.Pipe?.Dispose();
        (Connected, CannotSay) = (false, []);
    }

    public void Dispose() => Stop();

    static byte[] Line(IReadOnlyList<string> starts, IReadOnlyCollection<string> phrases) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { app = "517 Light Control", starts, phrases }) + "\n");

    async Task Serve(Session s)
    {
        while (!s.End.IsCancellationRequested)
        {
            try
            {
                // Windows lets only programs of the same user connect.
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                s.Pipe = pipe;
                await pipe.WaitForConnectionAsync(s.End.Token);
                Post(s, () => { Connected = true; Changed?.Invoke(); });
                await Send(s, pipe);
                await Read(s, pipe);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException) { }
            Post(s, () => { if (Connected) { (Connected, CannotSay) = (false, []); Changed?.Invoke(); } });
            // For example while an earlier pipe is still being closed.
            try { await Task.Delay(200, s.End.Token); } catch (OperationCanceledException) { }
        }
    }

    static async Task Send(Session s, NamedPipeServerStream pipe)
    {
        await s.Writing.WaitAsync();
        try { await pipe.WriteAsync(s.Message, s.End.Token); }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { } // reading notices it too
        finally { s.Writing.Release(); }
    }

    async Task Read(Session s, NamedPipeServerStream pipe)
    {
        var line = new MemoryStream();
        var buffer = new byte[4096];
        while (await pipe.ReadAsync(buffer, s.End.Token) is > 0 and var count)
        {
            foreach (byte b in buffer.AsSpan(0, count).ToArray())
            {
                if (b != '\n') { line.WriteByte(b); continue; }
                Understand(s, line.ToArray());
                line.SetLength(0);
            }
            if (line.Length > LongestLine) return;
        }
    }

    void Understand(Session s, byte[] line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var message = document.RootElement;
            if (message.ValueKind != JsonValueKind.Object) return;
            if (message.TryGetProperty("heard", out var heard) && message.TryGetProperty("sure", out var sure) && heard.ValueKind == JsonValueKind.String && sure.ValueKind == JsonValueKind.Number)
            {
                var (text, how) = (heard.GetString()!, sure.GetDouble());
                Post(s, () => Heard?.Invoke(text, how));
            }
            else if (message.TryGetProperty("unknown", out var unknown) && unknown.ValueKind == JsonValueKind.Array && unknown.EnumerateArray().All(w => w.ValueKind == JsonValueKind.String))
            {
                string[] words = [.. unknown.EnumerateArray().Select(w => w.GetString()!)];
                Post(s, () => { CannotSay = words; Changed?.Invoke(); });
            }
        }
        catch (JsonException) { }
    }

    /// <summary>What comes after stopping belongs to nobody any more.</summary>
    void Post(Session s, Action act) => post(() => { if (session == s) act(); });
}
