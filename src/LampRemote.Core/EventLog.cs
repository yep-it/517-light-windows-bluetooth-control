namespace LampRemote;

/// <summary>
/// What the app heard and did, newest last, for finding out why the lamp did something. A plain text file that stays on this PC.
/// Can be used from any thread.
/// </summary>
public sealed class EventLog(string path, TimeProvider clock)
{
    const int MaxLines = 2000, TrimAt = 2500;

    readonly Lock gate = new();
    int? lines;

    public string FilePath => path;

    public void Write(string text)
    {
        lock (gate)
        {
            try
            {
                lines ??= File.Exists(path) ? File.ReadLines(path).Count() : 0;
                File.AppendAllText(path, $"{clock.GetLocalNow():yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
                if (++lines <= TrimAt) return;
                string[] newest = [.. File.ReadLines(path).TakeLast(MaxLines)];
                File.WriteAllLines(path, newest);
                lines = newest.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the lamp matters more than its log
        }
    }
}
